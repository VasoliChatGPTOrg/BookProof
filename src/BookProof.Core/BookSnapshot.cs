using System.IO.Compression;
using System.Text;

namespace BookProof.Core;

internal sealed class SnapshotAssets
{
    private readonly Dictionary<string, byte[ ]> _last = new( StringComparer.Ordinal );
    internal byte[ ] Capture( string path, byte[ ] bytes )
    {
        if ( _last.TryGetValue( path, out var prior ) && prior.AsSpan( ).SequenceEqual( bytes ) )
            return prior;
        return _last[ path ] = bytes.ToArray( );
    }
    internal void Clear( )=>_last.Clear( );
    internal void Retain( IEnumerable<string> paths )
    {
        var keep = paths.ToHashSet( StringComparer.Ordinal );
        foreach ( var path in _last.Keys.Where( path=>! keep.Contains( path ) ).ToArray( ) )
        {
            _last.Remove( path );
        }
    }
}

internal sealed class BookSnapshot
{
    private readonly string _name, _main;
    private readonly string? _sourcePath;
    private readonly bool _epub;
    private readonly Dictionary<string, byte[ ]> _resources;
    private readonly MetadataItem[ ] _metadata;
    private readonly string[ ] _warnings;
    internal IEnumerable<byte[ ]> Assets=>_resources.Values;
    private BookSnapshot( Book book, Dictionary<string, byte[ ]> resources )
    {
        _name = book.Name;
        _sourcePath = book.SourcePath;
        _epub = book.IsEpub;
        _main = book.IsEpub ? "":book.Documents[ 0 ].Path;
        _resources = resources;
        _metadata = book.Metadata.ToArray( );
        _warnings = book.ImportWarnings.ToArray( );
    }
    internal static BookSnapshot Capture( Book book, SnapshotAssets? assets = null, CancellationToken ct = default )
    {
        var documents = book.AllDocuments.ToDictionary( document=>document.Path );
        var resources = new Dictionary<string, byte[ ]>( StringComparer.Ordinal );
        foreach ( var ( path, bytes ) in book.Resources )
        {
            ct.ThrowIfCancellationRequested( );
            var data = documents.TryGetValue( path, out var document ) && document.Dirty ? Encoding.UTF8.GetBytes( document.Serialize( ) ):bytes;
            resources[ path ] = assets?.Capture( path, data ) ?? data.ToArray( );
        }
        assets?.Retain( resources.Keys );
        return new( book, resources );
    }
    internal Task<byte[ ]> ExportAsync( CancellationToken ct = default )=>Task.Run( async ( )=>
    {
        ct.ThrowIfCancellationRequested( );
        if ( ! _epub )
            return _resources[ _main ].ToArray( );
        using var memory = new MemoryStream( );
        using ( var archive = new ZipArchive( memory, ZipArchiveMode.Create, true ) )
        {
            var mime = archive.CreateEntry( "mimetype", CompressionLevel.NoCompression );
            await using ( var stream = mime.Open( ) )
            {
                await stream.WriteAsync( Encoding.ASCII.GetBytes( "application/epub+zip" ), ct );
            }

            foreach ( var ( path, bytes ) in _resources )
            {
                if ( path == "mimetype" )
                    continue;
                var entry = archive.CreateEntry( path, CompressionLevel.Optimal );
                await using var stream = entry.Open( );
                await stream.WriteAsync( bytes, ct );
            }
        }
        return memory.ToArray( );
    },
ct );
    internal async Task<Book> RestoreAsync( CancellationToken ct = default )
    {
        var bytes = await ExportAsync( ct ).ConfigureAwait( false );
        var book = await Book.LoadBytesAsync( _name, bytes, _sourcePath, false, ct ).ConfigureAwait( false );
        if ( ! _epub )
        {
            foreach ( var ( path, data ) in _resources )
            {
                if ( path != _main )
                {
                    book.Resources[ path ] = data.ToArray( );
                }
            }

            await book.AttachStylesAsync( ct ).ConfigureAwait( false );
        }
        book.Metadata.Clear( );
        book.Metadata.AddRange( _metadata );
        book.ImportWarnings.Clear( );
        book.ImportWarnings.AddRange( _warnings );
        return book;
    }
}
