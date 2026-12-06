using System.IO.Compression;
using System.Text;

namespace Vipl.BookProof.Core;

/// <summary>
/// An immutable copy of a book revision: the bytes of every resource as the revision holds them, edited documents
/// serialized, with its metadata and the reading order of its content documents. It is captured on the thread that owns
/// the book and can then be read on any thread, for example by a background print layout, without touching the book.
/// </summary>
public sealed class BookSnapshot
{
    private readonly string _name, _main;
    private readonly ImmutableArray<string> _spine;
    private readonly string? _sourcePath, _navigation;
    private readonly bool _epub;
    private readonly ImmutableArray<byte> _original;
    private readonly ImmutableDictionary<string, ImmutableArray<byte>> _resources;
    private readonly ImmutableArray<MetadataItem> _metadata;
    private readonly string[] _warnings;
    private readonly ClassReferenceIndex.Snapshot? _classReferences;

    internal IEnumerable<ImmutableArray<byte>> Assets => _resources.Values;

    /// <summary>The book's name, normally its file name.</summary>
    public string Name => _name;

    /// <summary>Whether the book is an EPUB; otherwise it is a single standalone document.</summary>
    public bool IsEpub => _epub;

    /// <summary>The paths of the content documents in reading order: the spine of an EPUB, or the one standalone document.</summary>
    public ImmutableArray<string> ReadingOrder => _spine;

    /// <summary>The book path of the EPUB navigation document, or null for a book without one.</summary>
    public string? NavigationPath => _navigation;

    /// <summary>The package metadata of the revision.</summary>
    public ImmutableArray<MetadataItem> Metadata => _metadata;

    /// <summary>The bytes of the resource at the book path, as the revision holds it.</summary>
    public bool TryGetResource( string path, out ImmutableArray<byte> bytes ) => _resources.TryGetValue( path, out bytes );

    internal bool HasSource( string path, string source ) => _resources.TryGetValue( path, out var bytes ) && Book.Decode( bytes ) == source;

    internal IEnumerable<KeyValuePair<string, ImmutableArray<byte>>> StandaloneAssets => _epub ? [] : _resources.Where( entry => entry.Key != _main );

    private BookSnapshot( Book book, ImmutableDictionary<string, ImmutableArray<byte>> resources, CancellationToken ct )
    {
        _name = book.Name;
        _sourcePath = book.SourcePath;
        _epub = book.IsEpub;
        _original = book.OriginalContent;
        _main = book.IsEpub ? "" : book.Documents[ 0 ].Path;
        _spine = [ .. book.Documents.Select( document => document.Path ) ];
        _resources = resources;
        _metadata = book.Metadata;
        _navigation = TableOfContents.NavigationPath( book );
        _warnings = book.ImportWarnings.ToArray();
        _classReferences = book.CaptureClassReferences( resources, ct );
    }

    /// <summary>Captures the book as it is now; call it on the thread that owns the book.</summary>
    public static BookSnapshot Capture( Book book, CancellationToken ct = default )
    {
        return new( book, book.CaptureSourceResources( ct ), ct );
    }

    internal Task<byte[]> ExportAsync( CancellationToken ct = default ) => Task.Run( async () =>
    {
        ct.ThrowIfCancellationRequested();
        if ( !_epub )
            return _resources[ _main ].ToArray();
        using var memory = new MemoryStream();
        using ( var archive = new ZipArchive( memory, ZipArchiveMode.Create, true ) )
        {
            var mime = archive.CreateEntry( EpubFormat.MimetypePath, CompressionLevel.NoCompression );
            var stream = mime.Open();
            await using ( stream.ConfigureAwait( false ) )
            {
                await stream.WriteAsync( Encoding.ASCII.GetBytes( EpubFormat.MimeType ), ct ).ConfigureAwait( false );
            }

            foreach ( var ( path, bytes ) in _resources )
            {
                if ( path == EpubFormat.MimetypePath )
                    continue;
                var entry = archive.CreateEntry( path, CompressionLevel.Optimal );
                var entryStream = entry.Open();
                await using var entryStreamScope = entryStream.ConfigureAwait( false );
                await entryStream.WriteAsync( bytes.AsMemory(), ct ).ConfigureAwait( false );
            }
        }
        return memory.ToArray();
    },
        ct );

    internal Task<Book> RestoreAsync( CancellationToken ct = default ) => RestoreAsync( true, ct );

    /// <param name="preserveMetadata">Whether the book gets the captured metadata back; false keeps the metadata its package reads.</param>
    /// <param name="ct">Cancels the restore.</param>
    internal async Task<Book> RestoreAsync( bool preserveMetadata, CancellationToken ct )
    {
        var book = await Book.RestoreSnapshotAsync( _name, _sourcePath, _epub, _main, _original, _resources, ct ).ConfigureAwait( false );
        if ( preserveMetadata )
        {
            book.ReplaceMetadata( _metadata );
        }
        book.RestoreImportWarnings( _warnings );
        book.RestoreClassReferences( _classReferences );
        return book;
    }
}
