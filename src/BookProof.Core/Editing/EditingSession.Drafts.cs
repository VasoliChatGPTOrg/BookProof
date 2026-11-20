namespace BookProof.Core;

/// <summary>Draft updates, draft application and change correction as revision transactions.</summary>
public sealed partial class EditingSession
{
    public void UpdateDraft( SourceBuffer buffer, string source )
    {
        if ( !Buffers.Contains( buffer ) )
        {
            throw new InvalidOperationException( ErrorText.BufferBelongsToAnotherSession );
        }

        buffer.Update( source, BookFor( buffer.Side )?.IsEpub == true );
    }

    public async Task ApplyDraftsAsync( CancellationToken ct = default )
    {
        var modified = Buffers
            .Where( b => b.Modified )
            .Select( b => ( Buffer: b, Revision: b.Revision, Draft: b.Draft, Baseline: b.Baseline ) )
            .ToArray();
        if ( modified.Length == 0 )
            return;
        var after = Project.After ?? throw new InvalidOperationException( ErrorText.OpenARevisionFirst );
        var revision = BookRevision.Capture( after );
        var snapshot = Capture( after, ct );
        var inputs = modified.Select( entry =>
            ( Path: entry.Buffer.Path, entry.Draft, MatchesBaseline: after.Resources.ContainsKey( entry.Buffer.Path ) && after.GetResourceSource( entry.Buffer.Path ) == entry.Baseline ) ).ToArray();
        var profile = Project.Profile;
        var staged = await Task.Run( async () =>
        {
            var book = await snapshot.Book.RestoreAsync( ct ).ConfigureAwait( false );
            foreach ( var input in inputs )
            {
                if ( !input.MatchesBaseline )
                {
                    throw new InvalidOperationException( ErrorText.Format( ErrorText.DraftConflictInReloadOrDiscardTheDraft, input.Path ) );
                }
            }

            // Drafts from Code, Design and batch commands may not break links, IDs, notes or page markers, nor add
            // what the active profile does not permit.
            var existing = EditConformance.Findings( book, profile, ct );
            var applied = await book.ApplyTextSourcesAsync( inputs.Select( input => new TextResourceEdit( input.Path, input.Draft ) ), ct ).ConfigureAwait( false );
            EditConformance.ThrowIfIntroduced( existing, applied, profile, ct );
            return applied;
        },
            ct ).ConfigureAwait( ConfigureAwaitOptions.ContinueOnCapturedContext | ConfigureAwaitOptions.ForceYielding );

        ct.ThrowIfCancellationRequested();
        if ( !revision.MatchesCurrent( Project.After ) )
        {
            throw new InvalidOperationException( ErrorText.TheRevisionChangedWhileApplyingDraftsRetryWithThe );
        }

        CommitRevision( snapshot, staged, () =>
        {
            foreach ( var buffer in modified )
            {
                buffer.Buffer.CommitBaseline( staged.GetResourceSource( buffer.Buffer.Path ), buffer.Revision );
            }
        } );
    }

    public async Task ReplaceChangeAsync( Comparison comparison, TextChange change, string replacement, CancellationToken ct = default )
    {
        if ( HasDrafts )
        {
            throw new InvalidOperationException( ErrorText.ApplyOrDiscardSourceDraftsBeforeCorrectingDifferences );
        }

        var after = Project.After ?? throw new InvalidOperationException( ErrorText.OpenARevisionFirst );
        var version = ChangeVersion;
        var original = BookRevision.Capture( Project.Before );
        var options = Project.Options;
        var revision = BookRevision.Capture( after );
        var snapshot = Capture( after, ct );
        var staged = await snapshot.Book.RestoreAsync( ct );
        var fresh = ComparisonEngine.Compare( original.Book!, staged, options, ct );
        var selected = fresh.Changes.FirstOrDefault( c => c.Fingerprint == change.Fingerprint )
            ?? throw new InvalidOperationException( ErrorText.ThisChangeIsStaleCompareAgain );
        TextEditor.Replace( fresh.After, selected.AfterStart, selected.AfterLength, replacement );
        if ( staged.IsEpub )
        {
            foreach ( var document in staged.AllDocuments.Where( d => d.Dirty ) )
            {
                SourceBuffer.ValidateXhtml( document.Serialize() );
            }
        }

        ct.ThrowIfCancellationRequested();
        if ( !revision.MatchesCurrent( Project.After ) || !original.MatchesCurrent( Project.Before ) ||
            options != Project.Options || version != ChangeVersion || HasDrafts )
        {
            throw new InvalidOperationException( ErrorText.TheSessionChangedWhileCorrectingTheDifferenceYourCurrent );
        }

        CommitRevision( snapshot, staged );
    }

    /// <summary>Records the undo snapshot, makes the staged book the revision, clears review marks and refreshes clean buffers.</summary>
    private void CommitRevision( Snapshot snapshot, Book staged, Action? acceptCommittedBuffers = null )
    {
        _history.Push( snapshot );
        Project.ReplaceBook( BookSide.Revision, staged );
        Project.ReplaceReviewed( [] );
        Touch();
        if ( acceptCommittedBuffers is not null )
        {
            AcceptBuffers( acceptCommittedBuffers );
        }

        RefreshCleanBuffers();
    }

    private void RefreshCleanBuffers()
    {
        AcceptBuffers( () =>
        {
            foreach ( var buffer in Buffers.Where( b => !b.Modified && b.Side == BookSide.Revision ) )
            {
                if ( Project.After?.FindResource( buffer.Path ) is { IsText: true } )
                {
                    buffer.Accept( Project.After.GetResourceSource( buffer.Path ) );
                }
            }
        } );
    }

    private void AcceptBuffers( Action action )
    {
        _acceptingBuffers = true;
        try
        {
            action();
        }
        finally
        {
            _acceptingBuffers = false;
        }
    }
}
