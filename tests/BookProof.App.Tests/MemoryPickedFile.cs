namespace Vipl.BookProof.App.Tests;

/// <summary>
/// The file a browser's save picker gives (#686, reference export from the browser build): it has a name and no path, and what is
/// written to it is kept in memory, as the browser keeps a download. Records how often it was opened for writing and its release.
/// </summary>
internal sealed class MemoryPickedFile( string name ) : IPickedFile
{
    private byte[] _written = [];

    public string Name => name;

    /// <summary>How often the file was opened for writing.</summary>
    internal int Writes { get; private set; }

    internal bool Disposed { get; private set; }

    internal byte[] Bytes => _written;

    public Task<Stream> OpenWriteAsync()
    {
        Writes ++;
        return Task.FromResult<Stream>( new KeptStream( this ) );
    }

    public void Dispose() => Disposed = true;

    /// <summary>Hands what was written to the file when the writer closes its stream.</summary>
    private sealed class KeptStream( MemoryPickedFile file ) : MemoryStream
    {
        protected override void Dispose( bool disposing )
        {
            if ( disposing )
            {
                file._written = ToArray();
            }

            base.Dispose( disposing );
        }
    }
}
