using System.Buffers;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using Vipl.BookProof.BookModel.Localization;

namespace Vipl.BookProof.BookModel;

public sealed partial class Book
{
    private const int StreamReadBufferBytes = 80 * 1024;
    private const int ArchiveNameCodePage = 437;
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
        else if ( book.IsPlainText )
        {
            var path = Path.ChangeExtension( name, EpubFormat.XhtmlExtension );
            var source = PlainText.ToXhtml( Path.GetFileNameWithoutExtension( name ), Named( name, () => Decode( bytes ) ) );
            book.Resources[ path ] = [ .. Encoding.UTF8.GetBytes( source ) ];
            await book.AddDocumentAsync( path, source, ct ).ConfigureAwait( false );
            book.ReadStandaloneMetadata();
        }
        else
        {
            if ( !EpubFormat.IsStandaloneDocument( Path.GetExtension( name ).ToLowerInvariant() ) )
            {
                throw new InvalidDataException( BookModelErrors.ChooseABookOrTextFile );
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
        await using var archive = OpenArchive();
        long total = 0;
        foreach ( var entry in archive.Entries )
        {
            ct.ThrowIfCancellationRequested();
            if ( entry.FullName.EndsWith( '/' ) || entry.FullName.EndsWith( '\\' ) )
                continue;
            if ( entry.Length > MaximumResourceBytes || ( total += entry.Length ) > MaximumBookBytes )
            {
                throw new InvalidDataException( BookModelErrors.EPUBExceedsTheDecompressedSizeLimit );
            }

            // Archives of old Windows tools separate folders with the character of that system.
            var key = NormalizePath( entry.FullName.Replace( '\\', '/' ) );
            if ( Resources.ContainsKey( key ) )
            {
                throw new InvalidDataException( ErrorText.Format( BookModelErrors.DuplicateEPUBResource, key ) );
            }

            await using var input = await entry.OpenAsync( ct );
            var content = await DeclaredContent.ReadAsync( input, entry.Length, key, ct ).ConfigureAwait( false );
            Resources[ key ] = ImmutableCollectionsMarshal.AsImmutableArray( content );
        }
    }

    /// <summary>Names without the mark of UTF-8 are UTF-8 all the same in most books, and otherwise in the code page of DOS that the ZIP format names.</summary>
    private ZipArchive OpenArchive()
    {
        var archive = Open( null );
        if ( !archive.Entries.Any( entry => entry.FullName.Contains( Rune.ReplacementChar.ToString(), StringComparison.Ordinal ) ) )
            return archive;
        archive.Dispose();
        Encoding.RegisterProvider( CodePagesEncodingProvider.Instance );
        return Open( Encoding.GetEncoding( ArchiveNameCodePage ) );

        ZipArchive Open( Encoding? names ) => new( new MemoryStream( Storage( OriginalContent ), writable: false ), ZipArchiveMode.Read, false, names );
    }

    /// <summary>Reads the package and its documents; a document that <paramref name="known"/> holds is taken over rather than parsed.</summary>
    private async Task LoadPackageAsync( IReadOnlyDictionary<string, ContentDocument>? known, CancellationToken ct )
    {
        if ( !Resources.TryGetValue( EpubFormat.ContainerPath, out var container ) )
        {
            throw new InvalidDataException( BookModelErrors.EPUBIsMissingMETAINFContainerXml );
        }

        // A container may offer the book in other formats as well, such as a PDF.
        var rootfiles = Named( EpubFormat.ContainerPath, () => ReadXml( container ) ).Descendants().Where( x => x.Name.LocalName == EpubElements.Rootfile ).ToArray();
        var rootfile = rootfiles.FirstOrDefault( x => ( string? ) x.Attribute( MarkupAttributes.MediaType ) == EpubFormat.MediaTypeFor( EpubFormat.PackageExtension ) ) ?? rootfiles.FirstOrDefault();
        PackagePath = NormalizePath( rootfile?.Attribute( MarkupAttributes.FullPath )?.Value.TrimStart( '/' )
            ?? throw new InvalidDataException( BookModelErrors.EPUBPackagePathIsMissing ) );
        if ( !Resources.TryGetValue( PackagePath, out var opf ) )
        {
            throw new InvalidDataException( BookModelErrors.EPUBPackageFileIsMissing );
        }

        var package = Named( PackagePath, () => ReadXml( opf ) );
        var items = EpubFormat.PackageChildren( package, EpubElements.Manifest ).ToArray();
        // An identifier that stands twice names the first item, as for every other reader.
        var manifest = items.ToLookup( x => ( string? ) x.Attribute( MarkupAttributes.Id ) ?? "" );
        ReadPackageMetadata( package );
        RestoreComposedNames( items );

        var encrypted = ObfuscatedFonts.Protected( Resources );
        var seen = new HashSet<string>();
        foreach ( var item in EpubFormat.PackageChildren( package, EpubElements.Spine ) )
        {
            ct.ThrowIfCancellationRequested();
            var id = ( string? ) item.Attribute( MarkupAttributes.Idref ) ?? "";
            var href = ( string? ) manifest[ id ].FirstOrDefault()?.Attribute( MarkupAttributes.Href );
            var path = FindPath( PackagePath, href ) ?? href ?? id;
            if ( !seen.Add( path ) )
                continue;
            if ( !Resources.TryGetValue( path, out var content ) )
            {
                _importWarnings.Add( ErrorText.Format( BookModelErrors.MissingSpineDocument, path ) );
                continue;
            }
            if ( !IsContentDocument( manifest[ id ].First(), path ) )
                continue;
            await AddAsync( path, content, true ).ConfigureAwait( false );
        }
        if ( Documents.Count == 0 )
        {
            throw new InvalidDataException( BookModelErrors.EPUBHasNoReadableXHTMLDocumentsInItsSpine );
        }

        foreach ( var item in items )
        {
            ct.ThrowIfCancellationRequested();
            if ( FindPath( PackagePath, ( string? ) item.Attribute( MarkupAttributes.Href ) ) is not { } path || !IsContentDocument( item, path )
                || !seen.Add( path ) || !Resources.TryGetValue( path, out var content ) )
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

            if ( encrypted.Contains( path ) )
            {
                throw new InvalidDataException( ErrorText.Format( BookModelErrors.EPUBIsProtected, path ) );
            }

            await AddDocumentAsync( path, Named( path, () => Decode( content ) ), ct, inSpine ).ConfigureAwait( false );
        }
    }

    /// <summary>Whether a manifest item is text to read: by its media type or, where that is an old or a wrong one, by the extension of its file.</summary>
    private static bool IsContentDocument( XElement item, string path ) =>
        ( ( string? ) item.Attribute( MarkupAttributes.MediaType ) )?.Split( ';' )[ 0 ].Trim().ToLowerInvariant() is EpubFormat.Xhtml or EpubFormat.Html
        || EpubFormat.IsStandaloneDocument( Path.GetExtension( path ).ToLowerInvariant() );

    /// <summary>Reads a file of the book; a failure says which file it is about.</summary>
    private static T Named<T>( string path, Func<T> read )
    {
        try
        {
            return read();
        }
        catch ( Exception error ) when ( error is XmlException or DecoderFallbackException or InvalidDataException )
        {
            throw new InvalidDataException( ErrorText.Format( BookModelErrors.Message, path, FailureReason.Of( error ) ), error );
        }
    }

    /// <summary>
    /// Gives a file the name under which the manifest lists it where the two differ only in how Unicode writes an accented letter, as they do in
    /// archives of macOS. The container format takes such names for the same.
    /// </summary>
    private void RestoreComposedNames( XElement[] items )
    {
        var listed = items.Select( item => FindPath( PackagePath!, ( string? ) item.Attribute( MarkupAttributes.Href ) ) ).OfType<string>().ToHashSet( StringComparer.Ordinal );
        foreach ( var path in listed.Where( path => !Resources.ContainsKey( path ) ).ToArray() )
        {
            var composed = path.Normalize();
            if ( Resources.Keys.FirstOrDefault( key => !listed.Contains( key ) && key.Normalize() == composed ) is not { } stored )
                continue;
            Resources[ path ] = Resources[ stored ];
            Resources.Remove( stored );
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
