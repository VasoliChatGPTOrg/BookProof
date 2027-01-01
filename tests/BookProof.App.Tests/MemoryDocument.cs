namespace Vipl.BookProof.App.Tests;

/// <summary>A document of a phone (#575): an address, a name and streams, but no path. It counts how often it was written.</summary>
internal sealed class MemoryDocument( string name, byte[]? bytes = null ) : IPickedDocument
{
    public string Name => name;

    public string Address => "content://documents/" + name;

    internal byte[] Bytes { get; private set; } = bytes ?? [];

    internal int Writes { get; private set; }

    /// <summary>The provider of the document refuses to read it.</summary>
    internal bool Unreadable { get; set; }

    internal bool ReadOnly { get; set; }

    internal void Replace( byte[] changed ) => Bytes = changed;

    public Task<Stream> OpenReadAsync() => Unreadable ? throw new InvalidOperationException( "The provider is gone" ) : Task.FromResult<Stream>( new MemoryStream( Bytes, false ) );

    public Task<Stream> OpenWriteAsync() => ReadOnly ? throw new IOException( "The provider refused the write" ) : Task.FromResult<Stream>( new WrittenStream( this ) );

    public Task<string?> KeepAccessAsync() => Task.FromResult<string?>( Address );

    public void Dispose()
    {
    }

    private sealed class WrittenStream( MemoryDocument document ) : MemoryStream
    {
        protected override void Dispose( bool disposing )
        {
            if ( disposing )
            {
                document.Bytes = ToArray();
                document.Writes ++;
            }

            base.Dispose( disposing );
        }
    }
}
