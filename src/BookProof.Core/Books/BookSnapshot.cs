using System.IO.Compression;
using System.Text;

namespace BookProof.Core;

internal sealed class BookSnapshot
{
    private readonly string _name, _main;
    private readonly string? _sourcePath;
    private readonly bool _epub;
    private readonly ImmutableDictionary<string, ImmutableArray<byte>> _resources;
    private readonly MetadataItem[] _metadata;
    private readonly string[] _warnings;

    internal IEnumerable<ImmutableArray<byte>> Assets => _resources.Values;

    internal IEnumerable<KeyValuePair<string, ImmutableArray<byte>>> StandaloneAssets => _epub ? [] : _resources.Where( entry => entry.Key != _main );

    private BookSnapshot( Book book, ImmutableDictionary<string, ImmutableArray<byte>> resources )
    {
        _name = book.Name;
        _sourcePath = book.SourcePath;
        _epub = book.IsEpub;
        _main = book.IsEpub ? "" : book.Documents[ 0 ].Path;
        _resources = resources;
        _metadata = book.Metadata.ToArray();
        _warnings = book.ImportWarnings.ToArray();
    }

    internal static BookSnapshot Capture( Book book, CancellationToken ct = default )
    {
        ct.ThrowIfCancellationRequested();
        var resources = book.Resources.Snapshot();
        foreach ( var document in book.AllDocuments.Where( document => document.Dirty ) )
        {
            ct.ThrowIfCancellationRequested();
            if ( resources.ContainsKey( document.Path ) )
            {
                resources = resources.SetItem( document.Path, [ .. Encoding.UTF8.GetBytes( document.Serialize() ) ] );
            }
        }
        return new( book, resources );
    }

    internal Task<byte[]> ExportAsync( CancellationToken ct = default ) => Task.Run( async () =>
    {
        ct.ThrowIfCancellationRequested();
        if ( !_epub )
            return _resources[ _main ].ToArray();
        using var memory = new MemoryStream();
        using ( var archive = new ZipArchive( memory, ZipArchiveMode.Create, true ) )
        {
            var mime = archive.CreateEntry( "mimetype", CompressionLevel.NoCompression );
            await using ( var stream = mime.Open() )
            {
                await stream.WriteAsync( Encoding.ASCII.GetBytes( "application/epub+zip" ), ct );
            }

            foreach ( var ( path, bytes ) in _resources )
            {
                if ( path == "mimetype" )
                    continue;
                var entry = archive.CreateEntry( path, CompressionLevel.Optimal );
                await using var stream = entry.Open();
                await stream.WriteAsync( bytes.AsMemory(), ct );
            }
        }
        return memory.ToArray();
    },
        ct );

    internal async Task<Book> RestoreAsync( CancellationToken ct = default )
    {
        var bytes = await ExportAsync( ct ).ConfigureAwait( false );
        var book = await Book.LoadBytesAsync( _name, bytes, _sourcePath, false, ct ).ConfigureAwait( false );
        if ( !_epub )
        {
            foreach ( var ( path, data ) in _resources )
            {
                if ( path != _main )
                {
                    book.Resources[ path ] = data;
                }
            }

            book.AttachStyles( ct );
        }
        book.Resources.ShareUnchanged( _resources );
        book.Metadata.Clear();
        book.Metadata.AddRange( _metadata );
        book.ImportWarnings.Clear();
        book.ImportWarnings.AddRange( _warnings );
        return book;
    }
}
