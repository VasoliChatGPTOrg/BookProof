namespace Vipl.BookProof.Projects;

public sealed partial class EditingSession
{
    /// <summary>
    /// Commits an edit that takes content from one resource of the revision to another, as it returns, or that returns null because it only
    /// removes a resource. Citations and coordinates, the reader's marks and the open documents follow the content, and go back with Undo.
    /// </summary>
    public async Task<ResourceMove?> EditResourcesAsync( Func<Book, ResourceMove?> edit, string staleMessage, CancellationToken ct = default )
    {
        ResourceMove? move = null;
        await RevisionTransactionAsync( ( book, _ ) => Task.FromResult( new RevisionEdit( book, [], move = edit( book ) ) ), staleMessage, ct );
        ReleaseMissingBuffers();
        return move;
    }

    /// <summary>Lets the workspace show content that moved where it is now, before anybody hears of the change.</summary>
    private void FollowContent( MovedContent? content )
    {
        if ( content is not null )
        {
            Workspace.Follow( BookSide.Revision, content, Project.After?.Resources.ContainsKey( content.Move.From.Path ) != true );
        }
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
