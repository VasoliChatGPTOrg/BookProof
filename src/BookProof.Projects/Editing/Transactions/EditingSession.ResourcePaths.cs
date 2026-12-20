namespace Vipl.BookProof.Projects;

public sealed partial class EditingSession
{
    /// <summary>
    /// Commits a change to one resource. A destination redirects matching citation and coordinate anchors.
    /// The workspace follows a rename and keeps its current document after a split. A removal has no destination.
    /// </summary>
    public async Task<string?> EditResourcePathAsync( string path, Func<Book, string?> edit, string staleMessage, CancellationToken ct = default )
    {
        string? destination = null;
        await RevisionTransactionAsync( ( book, _ ) =>
            {
                destination = edit( book );
                return Task.FromResult( new RevisionEdit( book, [], destination is null ? null : ( path, destination ) ) );
            },
            staleMessage,
            ct );
        if ( Project.After?.Resources.ContainsKey( path ) == true )
            return destination;
        if ( destination is not null )
        {
            Workspace.RenameResource( BookSide.Revision, path, destination );
        }
        ReleaseMissingBuffers();
        return destination;
    }

    /// <summary>Drops the clean revision buffers of files that a file operation renamed or removed.</summary>
    private void ReleaseMissingBuffers()
    {
        foreach ( var buffer in _buffers.Where( buffer => buffer.Side == BookSide.Revision && Project.After?.Resources.ContainsKey( buffer.Path ) != true ).ToArray() )
        {
            buffer.Changed -= OnBufferChanged;
            _buffers.Remove( buffer );
        }
    }
}
