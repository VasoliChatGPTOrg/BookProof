using System.Buffers.Binary;
using System.Collections.Immutable;
using System.Globalization;
using System.IO.Compression;
using System.Text;
using Vipl.BookProof.Lexicon.Localization;

namespace Vipl.BookProof.Lexicon;

internal sealed class StarDictProvider( Func<string, string> normalizeLanguage ) : ILexicalDictionaryProvider
{
    public ImmutableArray<string> FilePatterns { get; } = [ "*" + StarDictDictionary.InfoExtension ];

    public async Task<ILexicalDictionary> LoadAsync( string path, string? language, CancellationToken cancellationToken ) =>
        await StarDictDictionary.LoadAsync( path, language, normalizeLanguage, cancellationToken ).ConfigureAwait( false );
}

/// <summary>
/// Reads a StarDict dictionary (#440): the .ifo information file, the .idx or .idx.gz index, the .dict articles (plain,
/// or the gzip-compatible .dict.dz) and the optional .syn list of other forms that lead to a headword. The index and the
/// forms are held in memory; an article is read when it is asked for. Files are only read, never changed.
/// </summary>
public sealed class StarDictDictionary : ILexicalDictionary
{
    public const string InfoExtension = ".ifo";
    private const string InfoHeader = "StarDict's dict ifo file";
    private const string IndexExtension = ".idx", CompressedIndexExtension = ".idx.gz", ArticlesExtension = ".dict", CompressedArticlesExtension = ".dict.dz", FormsExtension = ".syn";
    private const string VersionKey = "version", NameKey = "bookname", OffsetBitsKey = "idxoffsetbits", SequenceKey = "sametypesequence";
    private const string AuthorKey = "author", DescriptionKey = "description";
    private const string IndexSizeKey = "idxfilesize", WordCountKey = "wordcount", FormCountKey = "synwordcount";
    private const string WideOffsets = "64";
    private static readonly ImmutableHashSet<string> SupportedVersions = [ "2.4.2", "3.0.0" ];

    /// <summary>The largest index, form list or compressed article file that is read into memory.</summary>
    private const long MaximumMemoryFileBytes = 512L * 1024 * 1024;

    /// <summary>The largest single article that is read; a longer one is cut at this length.</summary>
    private const int MaximumArticleBytes = 4 * 1024 * 1024;
    private const int BytesPerMegabyte = 1024 * 1024;

    private readonly record struct Article( string Headword, long Offset, uint Length );

    private readonly Article[] _articles;
    private readonly Dictionary<string, List<int>> _headwords = new( StringComparer.Ordinal );
    private readonly Dictionary<string, List<int>> _forms = new( StringComparer.Ordinal );
    private readonly string _articlesPath;
    private readonly byte[]? _inflated;
    private readonly string? _sequence;

    public LexicalDictionaryInfo Info { get; }

    private StarDictDictionary( LexicalDictionaryInfo info, Article[] articles, string articlesPath, byte[]? inflated, string? sequence,
        CancellationToken cancellationToken )
    {
        Info = info;
        _articles = articles;
        _articlesPath = articlesPath;
        _inflated = inflated;
        _sequence = sequence;
        for ( var index = 0; index < articles.Length; index ++ )
        {
            cancellationToken.ThrowIfCancellationRequested();
            Add( _headwords, Folded( articles[ index ].Headword ), index );
        }
    }

    /// <summary>Loads the dictionary whose information file is <paramref name="infoPath"/>, with the language the user assigns to its headwords.</summary>
    public static async Task<StarDictDictionary> LoadAsync( string infoPath, string? language, Func<string, string> normalizeLanguage, CancellationToken cancellationToken = default )
    {
        cancellationToken.ThrowIfCancellationRequested();
        if ( !infoPath.EndsWith( InfoExtension, StringComparison.OrdinalIgnoreCase ) )
        {
            throw new InvalidDataException( StarDictText.Message( "StarDictInfoFileExpected" ) );
        }

        var stem = infoPath[ .. ^ InfoExtension.Length ];
        var settings = ReadInfo( infoPath, await File.ReadAllTextAsync( Existing( infoPath ), Encoding.UTF8, cancellationToken ).ConfigureAwait( false ) );
        var wide = settings.GetValueOrDefault( OffsetBitsKey ) == WideOffsets;
        var ( indexPath, index ) = await ReadIndexFileAsync( stem, cancellationToken ).ConfigureAwait( false );
        ValidateDeclaredTotal( settings, IndexSizeKey, index.Length, indexPath );
        var plain = File.Exists( stem + ArticlesExtension );
        var articlesPath = plain ? stem + ArticlesExtension : Existing( stem + CompressedArticlesExtension );
        var inflated = plain ? null : await InflateAsync( articlesPath, cancellationToken ).ConfigureAwait( false );
        var articleBytes = inflated?.LongLength ?? new FileInfo( articlesPath ).Length;
        var articles = ReadIndex( indexPath, index, wide, ( ulong ) articleBytes, cancellationToken );
        ValidateDeclaredTotal( settings, WordCountKey, articles.Length, indexPath );
        var info = new LexicalDictionaryInfo( settings.GetValueOrDefault( NameKey, Path.GetFileNameWithoutExtension( infoPath ) ),
            string.IsNullOrWhiteSpace( language ) ? null : normalizeLanguage( language ),
            articles.Length,
            settings.GetValueOrDefault( AuthorKey, "" ),
            settings.GetValueOrDefault( DescriptionKey, "" ),
            infoPath );
        var dictionary = new StarDictDictionary( info, articles, articlesPath, inflated, settings.GetValueOrDefault( SequenceKey ), cancellationToken );
        var formsPath = stem + FormsExtension;
        var formCount = 0;
        if ( File.Exists( formsPath ) )
        {
            var forms = await ReadMemoryFileAsync( formsPath, cancellationToken ).ConfigureAwait( false );
            formCount = dictionary.ReadForms( formsPath, forms, cancellationToken );
        }

        cancellationToken.ThrowIfCancellationRequested();
        ValidateDeclaredTotal( settings, FormCountKey, formCount, formsPath );
        return dictionary;
    }

    public ImmutableArray<LexicalMatch> Find( string word, CancellationToken cancellationToken = default )
    {
        cancellationToken.ThrowIfCancellationRequested();
        var query = word.Normalize( NormalizationForm.FormC );
        var folded = Folded( query );
        var headwords = _headwords.GetValueOrDefault( folded ) ?? [];
        var forms = ( _forms.GetValueOrDefault( folded ) ?? [] ).Except( headwords );
        IEnumerable<( int Index, LexicalMatchKind Kind )> found = headwords
            .Select( index => ( index, _articles[ index ].Headword == query ? LexicalMatchKind.Exact : LexicalMatchKind.CaseFolded ) )
            .OrderBy( match => match.Item2 )
            .Concat( forms.Select( index => ( index, LexicalMatchKind.Inflected ) ) );
        var matches = ImmutableArray.CreateBuilder<LexicalMatch>();
        foreach ( var ( index, kind ) in found )
        {
            cancellationToken.ThrowIfCancellationRequested();
            var article = _articles[ index ];
            matches.Add( new( Info, new( article.Headword, Parts( ReadArticle( article ), article.Length ) ), kind ) );
        }

        cancellationToken.ThrowIfCancellationRequested();
        return matches.ToImmutable();
    }

    private static string Folded( string word ) => word.Normalize( NormalizationForm.FormC ).ToLowerInvariant();

    private static void Add( Dictionary<string, List<int>> map, string key, int index )
    {
        if ( !map.TryGetValue( key, out var list ) )
        {
            map[ key ] = list = [];
        }

        list.Add( index );
    }

    private static string Existing( string path ) => File.Exists( path ) ? path : throw new FileNotFoundException( StarDictText.Message( "StarDictFileMissing", Path.GetFileName( path ) ), path );

    private static Dictionary<string, string> ReadInfo( string path, string text )
    {
        var lines = text.Split( '\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries );
        if ( lines.Length == 0 || lines[ 0 ] != InfoHeader )
        {
            throw new InvalidDataException( StarDictText.Message( "StarDictInfoInvalid", Path.GetFileName( path ) ) );
        }

        var settings = lines
            .Skip( 1 )
            .Select( line => line.Split( '=', 2 ) )
            .Where( pair => pair.Length == 2 )
            .GroupBy( pair => pair[ 0 ], StringComparer.Ordinal )
            .ToDictionary( group => group.Key, group => group.First()[ 1 ], StringComparer.Ordinal );
        if ( !settings.TryGetValue( VersionKey, out var version ) || !SupportedVersions.Contains( version ) )
        {
            throw new InvalidDataException( StarDictText.Message( "StarDictVersionNotSupported", version ?? "" ) );
        }

        return settings;
    }

    private static async Task<byte[]> ReadMemoryFileAsync( string path, CancellationToken cancellationToken )
    {
        if ( new FileInfo( Existing( path ) ).Length > MaximumMemoryFileBytes )
        {
            throw TooLarge( path );
        }

        return await File.ReadAllBytesAsync( path, cancellationToken ).ConfigureAwait( false );
    }

    private static async Task<( string Path, byte[] Bytes )> ReadIndexFileAsync( string stem, CancellationToken cancellationToken )
    {
        var plainPath = stem + IndexExtension;
        var compressedPath = stem + CompressedIndexExtension;
        if ( File.Exists( plainPath ) || !File.Exists( compressedPath ) )
            return ( plainPath, await ReadMemoryFileAsync( plainPath, cancellationToken ).ConfigureAwait( false ) );

        return ( compressedPath, await InflateAsync( compressedPath, cancellationToken ).ConfigureAwait( false ) );
    }

    private static InvalidDataException TooLarge( string path ) => new( StarDictText.Message( "StarDictFileTooLarge", Path.GetFileName( path ), MaximumMemoryFileBytes / BytesPerMegabyte ) );

    private static InvalidDataException DamagedFile( string path ) => new( StarDictText.Message( "StarDictIndexInvalid", Path.GetFileName( path ) ) );

    private static void ValidateDeclaredTotal( Dictionary<string, string> settings, string key, int actual, string path )
    {
        if ( settings.TryGetValue( key, out var value ) && ( !int.TryParse( value.AsSpan().Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var declared ) || declared != actual ) )
        {
            throw DamagedFile( path );
        }
    }

    /// <summary>Inflates a gzip index or articles. The .dict.dz random-access table is not needed to read the articles whole.</summary>
    private static async Task<byte[]> InflateAsync( string path, CancellationToken cancellationToken )
    {
        await using var file = File.OpenRead( path );
        await using var gzip = new GZipStream( file, CompressionMode.Decompress );
        using var inflated = new MemoryStream();
        var buffer = new byte[ 81920 ];
        int read;
        while ( ( read = await gzip.ReadAsync( buffer, cancellationToken ).ConfigureAwait( false ) ) > 0 )
        {
            if ( inflated.Length + read > MaximumMemoryFileBytes )
            {
                throw TooLarge( path );
            }

            await inflated.WriteAsync( buffer.AsMemory( 0, read ), cancellationToken ).ConfigureAwait( false );
        }

        return inflated.ToArray();
    }

    /// <summary>Index entries are a UTF-8 headword ending in a zero byte, the article's offset and its length, both big-endian.</summary>
    private static Article[] ReadIndex( string path, byte[] index, bool wide, ulong articleBytes, CancellationToken cancellationToken )
    {
        var articles = new List<Article>();
        var offsetBytes = wide ? sizeof( long ) : sizeof( int );
        for ( var position = 0; position < index.Length; )
        {
            cancellationToken.ThrowIfCancellationRequested();
            var end = Array.IndexOf( index, ( byte ) 0, position );
            if ( end < 0 || end + 1 + offsetBytes + sizeof( int ) > index.Length )
            {
                throw DamagedFile( path );
            }

            var numbers = index.AsSpan( end + 1 );
            var offset = wide ? BinaryPrimitives.ReadUInt64BigEndian( numbers ) : BinaryPrimitives.ReadUInt32BigEndian( numbers );
            var length = BinaryPrimitives.ReadUInt32BigEndian( numbers[ offsetBytes .. ] );
            if ( offset > articleBytes || length > articleBytes - offset )
            {
                throw DamagedFile( path );
            }
            articles.Add( new( Encoding.UTF8.GetString( index, position, end - position ).Normalize( NormalizationForm.FormC ), ( long ) offset, length ) );
            position = end + 1 + offsetBytes + sizeof( int );
        }

        return [ .. articles ];
    }

    /// <summary>Form entries are a UTF-8 form ending in a zero byte and the big-endian position of its headword in the index.</summary>
    private int ReadForms( string path, byte[] forms, CancellationToken cancellationToken )
    {
        var count = 0;
        for ( var position = 0; position < forms.Length; )
        {
            cancellationToken.ThrowIfCancellationRequested();
            var end = Array.IndexOf( forms, ( byte ) 0, position );
            if ( end < 0 || end + 1 + sizeof( int ) > forms.Length )
            {
                throw DamagedFile( path );
            }

            var index = BinaryPrimitives.ReadUInt32BigEndian( forms.AsSpan( end + 1 ) );
            if ( index < _articles.Length )
            {
                Add( _forms, Folded( Encoding.UTF8.GetString( forms, position, end - position ) ), ( int ) index );
            }

            position = end + 1 + sizeof( int );
            count ++;
        }

        return count;
    }

    private byte[] ReadArticle( Article article )
    {
        var length = ( int ) Math.Min( article.Length, MaximumArticleBytes );
        if ( _inflated is not null )
            return [ .. _inflated.AsSpan( ( int ) article.Offset, length ) ];
        using var file = File.OpenRead( Existing( _articlesPath ) );
        if ( article.Length > file.Length - article.Offset )
        {
            throw DamagedFile( _articlesPath );
        }
        file.Seek( article.Offset, SeekOrigin.Begin );
        var bytes = new byte[ length ];
        return file.ReadAtLeast( bytes, bytes.Length, throwOnEndOfStream: false ) == bytes.Length
            ? bytes
            : throw DamagedFile( _articlesPath );
    }

    /// <summary>
    /// Splits an article into its typed parts. With a type sequence the types are not written in the article and the
    /// last part has no terminator; otherwise each part starts with its type. Text parts end in a zero byte, binary
    /// parts (upper-case types) start with their big-endian length and are skipped.
    /// </summary>
    private ImmutableArray<LexicalText> Parts( byte[] article, uint sourceLength )
    {
        var parts = ImmutableArray.CreateBuilder<LexicalText>();
        var position = 0;
        for ( var field = 0; position < article.Length && ( _sequence is null || field < _sequence.Length ); field ++ )
        {
            var type = _sequence is null ? ( char ) article[ position ++ ] : _sequence[ field ];
            var last = _sequence is not null && field == _sequence.Length - 1;
            if ( char.IsUpper( type ) )
            {
                if ( last )
                    break;
                if ( sourceLength - position < sizeof( uint ) )
                {
                    throw DamagedFile( _articlesPath );
                }
                if ( article.Length - position < sizeof( uint ) )
                    break;

                var binaryLength = BinaryPrimitives.ReadUInt32BigEndian( article.AsSpan( position ) );
                position += sizeof( uint );
                if ( binaryLength > sourceLength - position )
                {
                    throw DamagedFile( _articlesPath );
                }
                if ( binaryLength > article.Length - position )
                    break;

                position += ( int ) binaryLength;
                continue;
            }

            var end = last ? article.Length : Array.IndexOf( article, ( byte ) 0, position );
            end = end < 0 ? article.Length : end;
            var length = end - position;
            if ( Kind( type ) is { } kind && length > 0 )
            {
                parts.Add( new( kind, Encoding.UTF8.GetString( article, position, length ) ) );
            }

            position = end + 1;
        }

        return parts.ToImmutable();
    }

    private static LexicalTextKind? Kind( char type ) => type switch
    {
        'm' or 'l' => LexicalTextKind.Plain,
        'h' => LexicalTextKind.Html,
        't' or 'y' => LexicalTextKind.Phonetic,
        'g' or 'x' or 'k' or 'w' or 'n' => LexicalTextKind.Markup,
        _ => null
    };
}
