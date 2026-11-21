namespace BookProof.Core;

public sealed partial class EditingSession
{
    private void RequireRevisionContent( SourceBuffer buffer )
    {
        if ( !Buffers.Contains( buffer ) || buffer.Side != BookSide.Revision || buffer.ReadOnly || Project.After?.FindDocument( buffer.Path ) is null )
        {
            throw new BookOperationRefusedException( ErrorText.TheOriginalIsReadOnly );
        }
        if ( buffer.Error is not null )
        {
            throw new InvalidDataException( ErrorText.ContentRequiresValidDrafts );
        }
    }

    private Task RevisionTransactionAsync( Func<Book, CancellationToken, Task> edit, string staleMessage, CancellationToken ct )
        => RevisionTransactionAsync( async ( book, token ) =>
        {
            await edit( book, token ).ConfigureAwait( false );
            return book;
        }, staleMessage, ct );

    private async Task RevisionTransactionAsync( Func<Book, CancellationToken, Task<Book>> edit, string staleMessage, CancellationToken ct )
    {
        var after = Project.After ?? throw new BookOperationRefusedException( ErrorText.OpenARevisionEPUBFirst );
        if ( DraftPolicy.RevisionChangeBlocked( Buffers ) is { } blocked )
        {
            throw new BookOperationRefusedException( blocked );
        }

        var version = ChangeVersion;
        var revision = BookRevision.Capture( after );
        var buffered = Buffers.Select( b => ( Buffer: b, Revision: b.Revision, Draft: b.Draft, Baseline: b.Baseline, Modified: b.Modified ) ).ToArray();
        var before = Capture( after, ct );
        var decisions = CaptureReviewDecisions( ct );
        var reviewInputs = decisions.Inputs;
        var modified = buffered.Where( b => b.Modified ).ToArray();
        foreach ( var buffer in modified )
        {
            if ( after.GetResourceSource( buffer.Buffer.Path ) != buffer.Baseline )
            {
                throw new BookOperationRefusedException( DraftPolicy.Conflict( buffer.Buffer.Path ) );
            }
        }
        var profile = Project.Profile;
        var prepared = await Task.Run( async () =>
        {
            var staged = await before.Book.RestoreAsync( ct ).ConfigureAwait( false );
            if ( modified.Length > 0 )
            {
                // Pending drafts committed with a transaction follow the same integrity and profile rules as Apply.
                var existing = EditConformance.Findings( staged, profile, ct );
                staged = await staged.ApplyTextSourcesAsync( modified.Select( entry => new TextResourceEdit( entry.Buffer.Path, entry.Draft ) ), ct );
                EditConformance.ThrowIfIntroduced( existing, staged, profile, ct );
            }

            // Valid drafts form a separate checkpoint so Undo retains preceding source edits.
            var draftDecisions = modified.Length == 0 ? null : await reviewInputs.PrepareAsync( staged, ct ).ConfigureAwait( false );
            var checkpoint = draftDecisions is null ? before : new Snapshot( BookSnapshot.Capture( staged, ct ), [ .. draftDecisions.Reviewed ] );
            staged = await edit( staged, ct ).ConfigureAwait( false );
            foreach ( var document in staged.AllDocuments.Where( d => d.Dirty ) )
            {
                SourceBuffer.ValidateXhtml( document.Serialize() );
            }

            var committed = await BookSnapshot.Capture( staged, ct ).RestoreAsync( ct ).ConfigureAwait( false );
            return ( Revision: await reviewInputs.PrepareAsync( committed, ct ).ConfigureAwait( false ), Checkpoint: checkpoint );
        },
            ct );
        ct.ThrowIfCancellationRequested();
        if ( !revision.MatchesCurrent( Project.After ) || !decisions.IsCurrent( Project ) || version != ChangeVersion ||
            Buffers.Count != buffered.Length || buffered.Any( b => b.Buffer.Revision != b.Revision ) )
        {
            throw new BookOperationRefusedException( staleMessage );
        }

        if ( modified.Length > 0 )
        {
            _history.Push( before );
        }

        CommitRevision( prepared.Checkpoint,
            prepared.Revision,
            () =>
        {
            foreach ( var buffer in modified )
            {
                buffer.Buffer.Accept( prepared.Revision.Book.GetResourceSource( buffer.Buffer.Path ) );
            }
        } );
    }
}
