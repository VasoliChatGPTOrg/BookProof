namespace Vipl.BookProof.Core;

public sealed partial class EditingSession
{
    /// <summary>Adds an XHTML document after <paramref name="after"/> in the spine as one undoable transaction; returns its path.</summary>
    public async Task<string> AddDocumentAsync( string name, string title, string? after, CancellationToken ct = default )
    {
        string? path = null;
        await RevisionTransactionAsync( ( book, _ ) =>
            {
                path = BookFiles.AddDocument( book, name, title, after );
                return Task.CompletedTask;
            },
            ErrorText.TheFilesChangedBeforeTheOperationWasApplied,
            ct ).ConfigureAwait( false );
        return path!;
    }

    /// <summary>Renames a file and every reference to it as one undoable transaction; open documents follow the new path.</summary>
    public async Task<string> RenameResourceAsync( string path, string name, CancellationToken ct = default )
    {
        string? renamed = null;
        await RevisionTransactionAsync( ( book, _ ) =>
            {
                renamed = BookFiles.Rename( book, path, name );
                return Task.FromResult( new RevisionEdit( book, [], ( path, renamed ) ) );
            },
            ErrorText.TheFilesChangedBeforeTheOperationWasApplied,
            ct ).ConfigureAwait( false );
        Workspace.RenameResource( BookSide.Revision, path, renamed! );
        ReleaseMissingBuffers();
        return renamed!;
    }

    /// <summary>Splits a spine document at a top-level block boundary into a new document after it, as one undoable transaction.</summary>
    public async Task<string> SplitDocumentAsync( string path, string expectedSource, int offset, string name, CancellationToken ct = default )
    {
        string? created = null;
        await RevisionTransactionAsync( ( book, _ ) =>
            {
                created = BookFiles.Split( book, path, expectedSource, offset, name );
                return Task.FromResult( new RevisionEdit( book, [], ( path, created ) ) );
            },
            ErrorText.TheFilesChangedBeforeTheOperationWasApplied,
            ct ).ConfigureAwait( false );
        return created!;
    }

    /// <summary>Removes a file that nothing references as one undoable transaction.</summary>
    public async Task RemoveResourceAsync( string path, CancellationToken ct = default )
    {
        await RevisionTransactionAsync( ( book, _ ) =>
            {
                BookFiles.Remove( book, path );
                return Task.CompletedTask;
            },
            ErrorText.TheFilesChangedBeforeTheOperationWasApplied,
            ct ).ConfigureAwait( false );
        ReleaseMissingBuffers();
    }

    /// <summary>Moves a spine document earlier or later in reading order as one undoable transaction.</summary>
    public Task MoveInSpineAsync( string path, int offset, CancellationToken ct = default ) => RevisionTransactionAsync( ( book, _ ) =>
    {
        BookFiles.Move( book, path, offset );
        return Task.CompletedTask;
    },
        ErrorText.TheFilesChangedBeforeTheOperationWasApplied,
        ct );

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
