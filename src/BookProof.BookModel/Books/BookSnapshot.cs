using System.IO.Compression;
using System.Text;

namespace Vipl.BookProof.BookModel;

/// <summary>
/// An immutable copy of a book revision: the bytes of every resource as the revision holds them, edited documents
/// serialized, with its metadata and the reading order of its content documents. It is captured on the thread that owns
/// the book and can then be read on any thread, for example by a background print layout, without touching the book.
/// </summary>
public sealed class BookSnapshot
{
    private readonly string _main;
    private readonly string? _sourcePath;
    private readonly bool _epub;
    private readonly bool _plainText;
    private readonly ImmutableArray<byte> _original;
    private readonly ImmutableDictionary<string, ImmutableArray<byte>> _resources;
    private readonly string[] _warnings;
    private readonly ClassReferenceIndex.Snapshot? _classReferences;

    public IEnumerable<ImmutableArray<byte>> Assets => _resources.Values;

    public IReadOnlyDictionary<string, ImmutableArray<byte>> Resources => _resources;

    /// <summary>The book's name, normally its file name.</summary>
    public string Name { get; }

    /// <summary>The paths of the content documents in reading order: the spine of an EPUB, or the one standalone document.</summary>
    public ImmutableArray<string> ReadingOrder { get; }

    /// <summary>The book path of the EPUB navigation document, or null for a book without one.</summary>
    public string? NavigationPath { get; }

    /// <summary>The book path of the EPUB 2 NCX the package names, or null for a book without one (#589).</summary>
    public string? NcxPath { get; }

    /// <summary>Whether the spine of the revision states that its pages progress from right to left (#618).</summary>
    public bool PagesProgressRightToLeft { get; }

    /// <summary>The package metadata of the revision.</summary>
    public ImmutableArray<MetadataItem> Metadata { get; }

    /// <summary>The bytes of the resource at the book path, as the revision holds it.</summary>
    public bool TryGetResource( string path, out ImmutableArray<byte> bytes ) => _resources.TryGetValue( path, out bytes );

    /// <summary>The resource's text, or null if its bytes or declared encoding cannot be read.</summary>
    public string? DecodedResource( string path )
    {
        try
        {
            return TryGetResource( path, out var bytes ) ? Book.Decode( bytes ) : null;
        }
        catch ( Exception error ) when ( error is DecoderFallbackException or InvalidDataException )
        {
            return null;
        }
    }

    public bool HasSource( string path, string source ) => _resources.TryGetValue( path, out var bytes ) && Book.Decode( bytes ) == source;

    public IEnumerable<KeyValuePair<string, ImmutableArray<byte>>> StandaloneAssets => _epub ? [] : _resources.Where( entry => entry.Key != _main );

    private BookSnapshot( Book book, ImmutableDictionary<string, ImmutableArray<byte>> resources, CancellationToken ct )
    {
        Name = book.Name;
        _sourcePath = book.SourcePath;
        _epub = book.IsEpub;
        _plainText = book.IsPlainText;
        _original = book.OriginalContent;
        _main = book.IsEpub ? "" : book.Documents[ 0 ].Path;
        ReadingOrder = [ .. book.Documents.Select( document => document.Path ) ];
        _resources = resources;
        Metadata = book.Metadata;
        NavigationPath = EpubNavigationFiles.NavigationPath( book );
        NcxPath = EpubNavigationFiles.NcxPath( book );
        PagesProgressRightToLeft = TextDirection.PagesProgressRightToLeft( book );
        _warnings = [ .. book.ImportWarnings ];
        _classReferences = book.CaptureClassReferences( resources, ct );
    }

    private BookSnapshot( BookSnapshot captured, ImmutableDictionary<string, ImmutableArray<byte>> resources, ImmutableArray<string>? readingOrder = null )
    {
        Name = captured.Name;
        _sourcePath = captured._sourcePath;
        _epub = captured._epub;
        _plainText = captured._plainText;
        _original = captured._original;
        _main = captured._main;
        ReadingOrder = readingOrder ?? captured.ReadingOrder;
        _resources = resources;
        Metadata = captured.Metadata;
        NavigationPath = captured.NavigationPath;
        NcxPath = captured.NcxPath;
        PagesProgressRightToLeft = captured.PagesProgressRightToLeft;
        _warnings = captured._warnings;
        _classReferences = captured._classReferences;
    }

    /// <summary>
    /// A copy for export with the named XHTML documents encoded as UTF-8. Its class reference index remains the captured index.
    /// </summary>
    public BookSnapshot WithDocuments( IReadOnlyDictionary<string, string> sources ) => sources.Count == 0 ? this : new( this,
        _resources.SetItems( sources
        .Select( entry => KeyValuePair.Create( entry.Key, ImmutableArray.Create( Encoding.UTF8.GetBytes( XmlSyntax.NormalizeEncoding( entry.Value ) ) ) ) ) ) );

    /// <summary>Limits traversal to a range of documents while retaining all linked resources.</summary>
    public BookSnapshot ReadingRange( int start, int count ) => new( this, _resources, ReadingOrder.Slice( start, count ) );

    /// <summary>Captures the book as it is now; call it on the thread that owns the book.</summary>
    public static BookSnapshot Capture( Book book, CancellationToken ct = default )
    {
        return new( book, book.CaptureSourceResources( ct ), ct );
    }

    public Task<byte[]> ExportAsync( CancellationToken ct = default ) => Task.Run( async () =>
    {
        ct.ThrowIfCancellationRequested();
        if ( !_epub )
            return [ .. _plainText ? _original : _resources[ _main ] ];
        await using var memory = new MemoryStream();
        await using ( var archive = new ZipArchive( memory, ZipArchiveMode.Create, true ) )
        {
            var mime = archive.CreateEntry( EpubFormat.MimetypePath, CompressionLevel.NoCompression );
            await using ( var stream = await mime.OpenAsync( ct ) )
            {
                await stream.WriteAsync( Encoding.ASCII.GetBytes( EpubFormat.MimeType ), ct );
            }

            foreach ( var ( path, bytes ) in _resources )
            {
                if ( path == EpubFormat.MimetypePath )
                    continue;
                var entry = archive.CreateEntry( path, CompressionLevel.Optimal );
                await using var stream = await entry.OpenAsync( ct );
                await stream.WriteAsync( bytes.AsMemory(), ct );
            }
        }
        return memory.ToArray();
    },
        ct );

    public Task<Book> RestoreAsync( CancellationToken ct = default ) => RestoreAsync( true, ct );

    /// <param name="preserveMetadata">Whether the book gets the captured metadata back; false keeps the metadata its package reads.</param>
    /// <param name="ct">Cancels the restore.</param>
    internal async Task<Book> RestoreAsync( bool preserveMetadata, CancellationToken ct )
    {
        var book = await Book.RestoreSnapshotAsync( Name, _sourcePath, _epub, _main, _original, _resources, ct ).ConfigureAwait( false );
        if ( preserveMetadata )
        {
            book.ReplaceMetadata( Metadata );
        }
        book.RestoreImportWarnings( _warnings );
        book.RestoreClassReferences( _classReferences );
        return book;
    }
}
