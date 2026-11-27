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
        var buffered = Buffers.Select( buffer => ( Buffer: buffer, Revision: buffer.Revision ) ).ToArray();
        var after = Project.After ?? throw new BookOperationRefusedException( ErrorText.OpenARevisionFirst );
        var revision = BookRevision.Capture( after );
        var snapshot = Capture( after, ct );
        var decisions = CaptureReviewDecisions( ct );
        var reviewInputs = decisions.Inputs;
        var inputs = modified.Select( entry =>
            ( Path: entry.Buffer.Path, entry.Draft, MatchesBaseline: after.Resources.ContainsKey( entry.Buffer.Path ) && after.GetResourceSource( entry.Buffer.Path ) == entry.Baseline ) ).ToArray();
        ImmutableArray<DraftStyleInput> styleInputs = [ .. modified.Select( entry => new DraftStyleInput( entry.Buffer.Path, entry.Baseline, entry.Draft ) ) ];
        var profile = Project.Profile;
        var staged = await Task.Run( async () =>
        {
            var book = await snapshot.Book.RestoreAsync( ct ).ConfigureAwait( false );
            foreach ( var input in inputs )
            {
                if ( !input.MatchesBaseline )
                {
                    throw new BookOperationRefusedException( DraftPolicy.Conflict( input.Path ) );
                }
            }

            // Drafts from Code, Design and batch commands may not break links, IDs, notes or page markers, nor add
            // what the active profile does not permit.
            var existing = EditConformance.Findings( book, profile, ct );
            var applied = await book.ApplyTextSourcesAsync( inputs.Select( input => new TextResourceEdit( input.Path, input.Draft ) ), ct ).ConfigureAwait( false );
            EditConformance.ThrowIfIntroduced( existing, applied, profile, ct );
            var raw = await reviewInputs.PrepareAsync( applied, ct ).ConfigureAwait( false );
            var normalized = await DraftStyleNormalization.PrepareAsync( applied, styleInputs, profile, ct ).ConfigureAwait( false );
            if ( !normalized.Transformations.IsEmpty )
            {
                EditConformance.ThrowIfIntroduced( existing, normalized.Book, profile, ct );
            }
            var prepared = normalized.Transformations.IsEmpty ? raw : await reviewInputs.PrepareAsync( normalized.Book, ct ).ConfigureAwait( false );
            return ( Raw: raw, Normalized: prepared, normalized.Transformations );
        },
            ct ).ConfigureAwait( ConfigureAwaitOptions.ContinueOnCapturedContext | ConfigureAwaitOptions.ForceYielding );

        ct.ThrowIfCancellationRequested();
        if ( !revision.MatchesCurrent( Project.After ) || !decisions.IsCurrent( Project ) )
        {
            throw new BookOperationRefusedException( ErrorText.TheRevisionChangedWhileApplyingDraftsRetryWithThe );
        }

        // A newer draft still commits the original captured sources, with their original rules intact.
        // Optional cleanup is adopted only when every captured buffer remains current.
        var current = buffered.Length == Buffers.Count && buffered.All( entry => entry.Buffer.Revision == entry.Revision );
        var committed = current ? staged.Normalized : staged.Raw;
        ImmutableArray<SourceFileTransformation> transformations = current ? staged.Transformations : [];
        CommitRevision( snapshot,
            committed,
            () =>
        {
            foreach ( var buffer in modified )
            {
                buffer.Buffer.CommitBaseline( committed.Book.GetResourceSource( buffer.Buffer.Path ), buffer.Revision,
                    transformations.FirstOrDefault( file => file.Path == buffer.Buffer.Path ) );
            }
        },
            transformations );
    }

    public Task ReplaceChangeAsync( Comparison comparison, TextChange change, string replacement, CancellationToken ct = default )
        => ReviewChangeAsync( comparison, change, ChangeReviewAction.ApplyCorrection, replacement, ct );

    /// <summary>Adopts the staged content and its matching review decisions as one history transaction.</summary>
    private void CommitRevision( Snapshot snapshot, PreparedRevision staged, Action? acceptCommittedBuffers = null,
        ImmutableArray<SourceFileTransformation> transformations = default )
    {
        _history.Push( snapshot );
        Project.ReplaceBook( BookSide.Revision, staged.Book );
        Project.ReplaceReviewed( staged.Reviewed );
        Touch();
        if ( acceptCommittedBuffers is not null )
        {
            AcceptBuffers( acceptCommittedBuffers );
        }

        RefreshCleanBuffers( transformations );
        if ( !transformations.IsDefaultOrEmpty )
        {
            foreach ( var transformation in transformations )
            {
                transformation.MapView( Workspace.ViewFor( BookSide.Revision, transformation.Path ) );
            }
        }
    }

    private void RefreshCleanBuffers( ImmutableArray<SourceFileTransformation> transformations = default )
    {
        AcceptBuffers( () =>
        {
            foreach ( var buffer in Buffers.Where( b => !b.Modified && b.Side == BookSide.Revision ) )
            {
                if ( Project.After?.FindResource( buffer.Path ) is { IsText: true } )
                {
                    buffer.Accept( Project.After.GetResourceSource( buffer.Path ), transformations.IsDefaultOrEmpty ? null
                        : transformations.FirstOrDefault( file => file.Path == buffer.Path ) );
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
