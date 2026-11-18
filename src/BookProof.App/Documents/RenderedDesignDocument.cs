namespace BookProof.App.Documents;

internal sealed class RenderedDesignDocument( SourceBuffer buffer, Book? book ) : IDisposable
{
    private int _revision = buffer.Revision;

    internal SourceBuffer Buffer { get; } = buffer;

    internal DesignDocument Model { get; } = new( buffer.ValidPreview, book, buffer.Path );

    internal Dictionary<int, Control> Blocks { get; } = [];

    internal bool IsOpen { get; private set; } = true;

    internal bool IsCurrent => IsOpen && _revision == Buffer.Revision;

    internal void AcceptRevision() => _revision = Buffer.Revision;

    public void Dispose()
    {
        if ( !IsOpen )
            return;
        IsOpen = false;
        Model.Dispose();
    }
}
