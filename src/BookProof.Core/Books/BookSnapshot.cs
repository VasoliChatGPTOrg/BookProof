using System.IO.Compression;
using System.Text;

namespace Vipl.BookProof.Core;

internal sealed class BookSnapshot
{
    private readonly string _name, _main;
    private readonly string? _sourcePath;
    private readonly bool _epub;
    private readonly ImmutableArray<byte> _original;
    private readonly ImmutableDictionary<string, ImmutableArray<byte>> _resources;
    private readonly ImmutableArray<MetadataItem> _metadata;
    private readonly string[] _warnings;
    private readonly ClassReferenceIndex.Snapshot? _classReferences;

    internal IEnumerable<ImmutableArray<byte>> Assets => _resources.Values;

    internal bool HasSource( string path, string source ) => _resources.TryGetValue( path, out var bytes ) && Book.Decode( bytes ) == source;

    internal IEnumerable<KeyValuePair<string, ImmutableArray<byte>>> StandaloneAssets => _epub ? [] : _resources.Where( entry => entry.Key != _main );

    private BookSnapshot( Book book, ImmutableDictionary<string, ImmutableArray<byte>> resources, CancellationToken ct )
    {
        _name = book.Name;
        _sourcePath = book.SourcePath;
        _epub = book.IsEpub;
        _original = book.OriginalContent;
        _main = book.IsEpub ? "" : book.Documents[ 0 ].Path;
        _resources = resources;
        _metadata = book.Metadata;
        _warnings = book.ImportWarnings.ToArray();
        _classReferences = book.CaptureClassReferences( resources, ct );
    }

    internal static BookSnapshot Capture( Book book, CancellationToken ct = default )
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
            await using ( var stream = mime.Open() )
            {
                await stream.WriteAsync( Encoding.ASCII.GetBytes( EpubFormat.MimeType ), ct );
            }

            foreach ( var ( path, bytes ) in _resources )
            {
                if ( path == EpubFormat.MimetypePath )
                    continue;
                var entry = archive.CreateEntry( path, CompressionLevel.Optimal );
                await using var stream = entry.Open();
                await stream.WriteAsync( bytes.AsMemory(), ct );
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
