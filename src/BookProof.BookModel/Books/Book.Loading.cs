using System.Buffers;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Text;
using System.Xml.Linq;
using Vipl.BookProof.BookModel.Localization;

namespace Vipl.BookProof.BookModel;

public sealed partial class Book
{
    private const int StreamReadBufferBytes = 80 * 1024;
    private const long MaximumBookBytes = 512L * 1024 * 1024;
    public const long MaximumResourceBytes = 64L * 1024 * 1024;

    public static async Task<Book> LoadAsync( string path, CancellationToken ct = default )
    {
        CheckInputSize( new FileInfo( path ).Length );
        var bytes = await File.ReadAllBytesAsync( path, ct ).ConfigureAwait( false );
        return await LoadOwnedAsync( Path.GetFileName( path ), ImmutableCollectionsMarshal.AsImmutableArray( bytes ), path, ct ).ConfigureAwait( false );
    }

    public static Task<Book> LoadBytesAsync( string name, byte[] bytes, string? sourcePath = null, CancellationToken ct = default )
    {
        ct.ThrowIfCancellationRequested();
        CheckInputSize( bytes.LongLength );
        return LoadOwnedAsync( name, [ .. bytes ], sourcePath, ct );
    }

    /// <summary>Loads a selected file when the storage provider exposes a stream without a local path.</summary>
    public static async Task<Book> LoadStreamAsync( string name, Stream stream, CancellationToken ct = default )
    {
        if ( stream.CanSeek )
        {
            CheckInputSize( stream.Length - stream.Position );
        }
        using var content = new MemoryStream();
        var buffer = ArrayPool<byte>.Shared.Rent( StreamReadBufferBytes );
        try
        {
            int read;
            while ( ( read = await stream.ReadAsync( buffer.AsMemory(), ct ).ConfigureAwait( false ) ) > 0 )
            {
                CheckInputSize( content.Length + read );
                await content.WriteAsync( buffer.AsMemory( 0, read ), ct ).ConfigureAwait( false );
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return( buffer );
        }
        ct.ThrowIfCancellationRequested();
        return await LoadOwnedAsync( name, ImmutableCollectionsMarshal.AsImmutableArray( content.ToArray() ), null, ct ).ConfigureAwait( false );
    }

    private static async Task<Book> LoadOwnedAsync( string name, ImmutableArray<byte> bytes, string? sourcePath, CancellationToken ct )
    {
        CheckInputSize( bytes.Length );
        var book = new Book
        {
            Name = name,
            OriginalContent = bytes,
            SourcePath = sourcePath,
            IsEpub = name.EndsWith( EpubFormat.Extension, StringComparison.OrdinalIgnoreCase )
        };
        if ( book.IsEpub )
        {
            await book.ReadArchiveAsync( ct ).ConfigureAwait( false );
            await book.LoadPackageAsync( null, ct ).ConfigureAwait( false );
        }
        else
        {
            if ( !EpubFormat.IsStandaloneDocument( Path.GetExtension( name ).ToLowerInvariant() ) )
            {
                throw new InvalidDataException( BookModelErrors.ChooseAnEPUBHTMLOrXHTMLFile );
            }

            book.Resources[ name ] = bytes;
            await book.AddDocumentAsync( name, Decode( bytes ), ct ).ConfigureAwait( false );
            if ( sourcePath is not null )
            {
                await book.LoadHtmlAssetsAsync( sourcePath, ct ).ConfigureAwait( false );
            }

            book.ReadStandaloneMetadata();
        }
        book.AttachStyles( ct );
        return book;
    }

    private static void CheckInputSize( long length )
    {
        if ( length > MaximumBookBytes )
        {
            throw new InvalidDataException( BookModelErrors.FileExceedsThe512MiBInputLimit );
        }
    }

    private async Task ReadArchiveAsync( CancellationToken ct )
    {
        await using var archive = new ZipArchive( new MemoryStream( Storage( OriginalContent ), writable: false ), ZipArchiveMode.Read );
        long total = 0;
        foreach ( var entry in archive.Entries )
        {
            ct.ThrowIfCancellationRequested();
            if ( entry.FullName.EndsWith( '/' ) )
                continue;
            if ( entry.Length > MaximumResourceBytes || ( total += entry.Length ) > MaximumBookBytes )
            {
                throw new InvalidDataException( BookModelErrors.EPUBExceedsTheDecompressedSizeLimit );
            }

            var key = NormalizePath( entry.FullName );
            if ( Resources.ContainsKey( key ) )
            {
                throw new InvalidDataException( ErrorText.Format( BookModelErrors.DuplicateEPUBResource, key ) );
            }

            await using var input = await entry.OpenAsync( ct );
            using var memory = new MemoryStream();
            await input.CopyToAsync( memory, ct ).ConfigureAwait( false );
            Resources[ key ] = ImmutableCollectionsMarshal.AsImmutableArray( memory.ToArray() );
        }
    }

    /// <summary>Reads the package and its documents; a document that <paramref name="known"/> holds is taken over rather than parsed.</summary>
    private async Task LoadPackageAsync( IReadOnlyDictionary<string, ContentDocument>? known, CancellationToken ct )
    {
        if ( !Resources.TryGetValue( EpubFormat.ContainerPath, out var container ) )
        {
            throw new InvalidDataException( BookModelErrors.EPUBIsMissingMETAINFContainerXml );
        }

        var containerXml = ReadXml( container );
        PackagePath = NormalizePath( containerXml.Descendants().FirstOrDefault( x => x.Name.LocalName == EpubElements.Rootfile )?.Attribute( MarkupAttributes.FullPath )?.Value
            ?? throw new InvalidDataException( BookModelErrors.EPUBPackagePathIsMissing ) );
        if ( !Resources.TryGetValue( PackagePath, out var opf ) )
        {
            throw new InvalidDataException( BookModelErrors.EPUBPackageFileIsMissing );
        }

        var package = ReadXml( opf );
        var manifest = EpubFormat.PackageChildren( package, EpubElements.Manifest ).ToDictionary( x => ( string? ) x.Attribute( MarkupAttributes.Id ) ?? Guid.NewGuid().ToString() );
        ReadPackageMetadata( package );

        var seen = new HashSet<string>();
        foreach ( var item in EpubFormat.PackageChildren( package, EpubElements.Spine ) )
        {
            ct.ThrowIfCancellationRequested();
            if ( !manifest.TryGetValue( ( string? ) item.Attribute( MarkupAttributes.Idref ) ?? "", out var resource ) )
                continue;
            var path = ResolvePath( PackagePath, ( string? ) resource.Attribute( MarkupAttributes.Href ) ?? "" );
            if ( !seen.Add( path ) )
                continue;
            if ( !Resources.TryGetValue( path, out var content ) )
            {
                _importWarnings.Add( ErrorText.Format( BookModelErrors.MissingSpineDocument, path ) );
                continue;
            }
            if ( ( string? ) resource.Attribute( MarkupAttributes.MediaType ) is not ( EpubFormat.Xhtml or EpubFormat.Html ) )
                continue;
            await AddAsync( path, content, true ).ConfigureAwait( false );
        }
        if ( Documents.Count == 0 )
        {
            throw new InvalidDataException( BookModelErrors.EPUBHasNoReadableXHTMLDocumentsInItsSpine );
        }

        foreach ( var item in manifest.Values )
        {
            ct.ThrowIfCancellationRequested();
            if ( ( string? ) item.Attribute( MarkupAttributes.MediaType ) is not ( EpubFormat.Xhtml or EpubFormat.Html ) )
                continue;
            var path = ResolvePath( PackagePath, ( string? ) item.Attribute( MarkupAttributes.Href ) ?? "" );
            if ( !seen.Add( path ) || !Resources.TryGetValue( path, out var content ) )
                continue;
            await AddAsync( path, content, false ).ConfigureAwait( false );
        }

        return;

        async Task AddAsync( string path, ImmutableArray<byte> content, bool inSpine )
        {
            if ( known?.TryGetValue( path, out var document ) == true )
            {
                AddParsedDocument( document, inSpine );
                return;
            }

            await AddDocumentAsync( path, Decode( content ), ct, inSpine ).ConfigureAwait( false );
        }
    }

    /// <summary>
    /// The book as it reads with other text in some of its files (#463). It shares every document that stays the same with this book, so the result
    /// is only read and never edited.
    /// </summary>
    /// <exception cref="InvalidDataException">The text of the package names no readable document.</exception>
    public async Task<Book> ReadWithAsync( IReadOnlyDictionary<string, string> sources, CancellationToken ct = default )
    {
        ArgumentNullException.ThrowIfNull( sources );
        var documents = AllDocuments.ToDictionary( document => document.Path, StringComparer.Ordinal );
        foreach ( var ( path, source ) in sources.Where( entry => documents.ContainsKey( entry.Key ) ) )
        {
            documents[ path ] = await ParseContentAsync( path, source, ct ).ConfigureAwait( false );
        }

        var book = new Book
        {
            Name = Name,
            SourcePath = SourcePath,
            IsEpub = IsEpub,
            Resources = ResourceMap.Restore( Resources.Snapshot().SetItems( sources.Select( entry =>
                KeyValuePair.Create( entry.Key, ImmutableCollectionsMarshal.AsImmutableArray( Encoding.UTF8.GetBytes( XmlSyntax.NormalizeEncoding( entry.Value ) ) ) ) ) ) )
        };
        if ( IsEpub )
        {
            await book.LoadPackageAsync( documents, ct ).ConfigureAwait( false );
        }
        else
        {
            book.AddParsedDocument( documents[ Documents[ 0 ].Path ], true );
        }

        return book;
    }

    /// <summary>Derives <see cref="Metadata"/> from the package document, after loading and after every metadata edit.</summary>
    internal void ReadPackageMetadata( XDocument package ) => ReplaceMetadata( PackageDocument.Metadata( package ) );

    private void ReadStandaloneMetadata()
    {
        var metadata = ImmutableArray.CreateBuilder<MetadataItem>();
        var title = Documents[ 0 ].Dom.Title;
        if ( !string.IsNullOrWhiteSpace( title ) )
        {
            metadata.Add( new MetadataItem( HtmlTags.Title, title, HtmlTags.Title ) );
        }

        foreach ( var meta in Documents[ 0 ].Dom.QuerySelectorAll( HtmlGrammar.NamedMetadata ) )
        {
            metadata.Add( new MetadataItem( meta.GetAttribute( MarkupAttributes.Name )!, meta.GetAttribute( MarkupAttributes.Content ) ?? "", HtmlGrammar.NamedMetadata ) );
        }
        Metadata = metadata.ToImmutable();
    }

    internal static async Task<Book> RestoreSnapshotAsync( string name, string? sourcePath, bool epub, string main,
        ImmutableArray<byte> original, ImmutableDictionary<string, ImmutableArray<byte>> resources, CancellationToken ct )
    {
        ct.ThrowIfCancellationRequested();
        var book = new Book
        {
            Name = name,
            OriginalContent = original,
            SourcePath = sourcePath,
            IsEpub = epub,
            Resources = ResourceMap.Restore( resources )
        };
        if ( epub )
        {
            await book.LoadPackageAsync( null, ct ).ConfigureAwait( false );
        }
        else
        {
            await book.AddDocumentAsync( main, Decode( resources[ main ] ), ct ).ConfigureAwait( false );
        }
        book.AttachStyles( ct );
        return book;
    }
}
