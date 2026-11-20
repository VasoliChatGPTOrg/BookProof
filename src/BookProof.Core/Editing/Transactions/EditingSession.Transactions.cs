namespace BookProof.Core;

public sealed partial class EditingSession
{
    private async Task RevisionTransactionAsync( Func<Book, CancellationToken, Task> edit, string staleMessage, CancellationToken ct )
    {
        var after = Project.After ?? throw new InvalidOperationException( ErrorText.OpenARevisionEPUBFirst );
        var version = ChangeVersion;
        var revision = BookRevision.Capture( after );
        var buffered = Buffers.Select( b => ( Buffer: b, Revision: b.Revision, Draft: b.Draft, Baseline: b.Baseline, Modified: b.Modified ) ).ToArray();
        var before = Capture( after, ct );
        var modified = buffered.Where( b => b.Modified ).ToArray();
        foreach ( var buffer in modified )
        {
            if ( after.GetResourceSource( buffer.Buffer.Path ) != buffer.Baseline )
            {
                throw new InvalidOperationException( ErrorText.Format( ErrorText.DraftConflictIn, buffer.Buffer.Path ) );
            }
        }
        var prepared = await Task.Run( async () =>
        {
            var staged = await before.Book.RestoreAsync( ct ).ConfigureAwait( false );
            staged = await staged.ApplyTextSourcesAsync( modified.Select( entry => new TextResourceEdit( entry.Buffer.Path, entry.Draft ) ), ct );
            // Valid drafts form a separate checkpoint so Undo retains preceding source edits.
            var checkpoint = modified.Length == 0 ? before : new Snapshot( BookSnapshot.Capture( staged, ct ), before.Reviewed );
            await edit( staged, ct ).ConfigureAwait( false );
            foreach ( var document in staged.AllDocuments.Where( d => d.Dirty ) )
            {
                SourceBuffer.ValidateXhtml( document.Serialize() );
            }

            var committed = await BookSnapshot.Capture( staged, ct ).RestoreAsync( ct ).ConfigureAwait( false );
            return ( Book: committed, Checkpoint: checkpoint );
        },
            ct );
        ct.ThrowIfCancellationRequested();
        if ( !revision.MatchesCurrent( Project.After ) || version != ChangeVersion || Buffers.Count != buffered.Length || buffered.Any( b => b.Buffer.Revision != b.Revision ) )
        {
            throw new InvalidOperationException( staleMessage );
        }

        if ( modified.Length > 0 )
        {
            _history.Push( before );
        }

        _history.Push( prepared.Checkpoint );
        Project.ReplaceBook( BookSide.Revision, prepared.Book );
        Touch();
        if ( modified.Length > 0 )
        {
            Project.ReplaceReviewed( [] );
        }

        AcceptBuffers( () =>
        {
            foreach ( var buffer in modified )
            {
                buffer.Buffer.Accept( prepared.Book.GetResourceSource( buffer.Buffer.Path ) );
            }
        } );
        RefreshCleanBuffers();
    }
}
