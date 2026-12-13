namespace Vipl.BookProof.Core;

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

    public Task ApplyDraftsAsync( CancellationToken ct = default ) => ApplyDraftsAsync( null, ct );

    public Task ApplySelectedDraftsAsync( IReadOnlySet<string> paths, CancellationToken ct = default ) => ApplyDraftsAsync( paths, ct );

    private async Task ApplyDraftsAsync( IReadOnlySet<string>? selected, CancellationToken ct )
    {
        var modified = Buffers
            .Where( b => b.Modified && ( selected is null || b.Side == BookSide.Revision && selected.Contains( b.Path ) ) )
            .Select( b => ( Buffer: b, b.Revision, b.Draft, b.Baseline ) )
            .ToArray();
        if ( selected is not null && modified.Length != selected.Count )
        {
            throw new BookOperationRefusedException( ErrorText.TheRevisionChangedWhileApplyingDraftsRetryWithThe );
        }
        if ( modified.Length == 0 )
            return;
        var buffered = Buffers.Select( buffer => ( Buffer: buffer, buffer.Revision ) ).ToArray();
        var after = Project.After ?? throw new BookOperationRefusedException( ErrorText.OpenARevisionFirst );
        var revision = BookRevision.Capture( after );
        var version = ChangeVersion;
        var snapshot = Capture( after, ct ) with
        {
            PreserveUnselectedDrafts = selected is not null
        };
        var decisions = CaptureReviewDecisions( ct );
        var reviewInputs = decisions.Inputs;
        var inputs = modified.Select( entry =>
            ( entry.Buffer.Path, entry.Draft, MatchesBaseline: after.Resources.ContainsKey( entry.Buffer.Path ) && after.GetResourceSource( entry.Buffer.Path ) == entry.Baseline ) ).ToArray();
        ImmutableArray<DraftStyleInput> styleInputs = [ .. modified.Select( entry => new DraftStyleInput( entry.Buffer.Path, entry.Baseline, entry.Draft ) ) ];
        string[] unselected = selected is null ? [] : [ .. Buffers.Where( buffer => buffer.Modified && !selected.Contains( buffer.Path ) ).Select( buffer => buffer.Path ) ];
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
            foreach ( var path in unselected )
            {
                if ( applied.FindResource( path ) is not { IsText: true } || !snapshot.Book.HasSource( path, applied.GetResourceSource( path ) ) )
                {
                    throw new BookOperationRefusedException( DraftPolicy.Conflict( path ) );
                }
            }
            var raw = await reviewInputs.PrepareAsync( applied, ct ).ConfigureAwait( false );
            if ( unselected.Length > 0 )
                return ( Raw: raw, Normalized: raw, Transformations: ImmutableArray<SourceFileTransformation>.Empty );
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
        if ( !revision.MatchesCurrent( Project.After ) || !decisions.IsCurrent( Project ) || selected is not null && ChangeVersion != version )
        {
            throw new BookOperationRefusedException( ErrorText.TheRevisionChangedWhileApplyingDraftsRetryWithThe );
        }

        // A newer draft still commits the original captured sources, with their original rules intact.
        // Optional cleanup is adopted only when every captured buffer remains current.
        var current = buffered.Length == Buffers.Count && buffered.All( entry => entry.Buffer.Revision == entry.Revision );
        var committed = current ? staged.Normalized : staged.Raw;
        var transformations = current ? staged.Transformations : [];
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
        ImmutableArray<SourceFileTransformation> transformations = default, CitationLibrary? citations = null, ReferenceSystemLibrary? references = null )
    {
        if ( citations is not null )
        {
            snapshot = snapshot with
            {
                Citations = Project.Citations
            };
            Project.ReplaceCitations( citations );
        }
        if ( references is not null )
        {
            snapshot = snapshot with
            {
                References = Project.References
            };
            Project.ReplaceReferences( references );
        }
        _history.Push( snapshot );
        Project.ReplaceBook( BookSide.Revision, staged.Book );
        Project.ReplaceReviewed( staged.Reviewed );
        Touch( SessionChangeKind.RevisionCommitted, BookSide.Revision );
        if ( acceptCommittedBuffers is not null )
        {
            AcceptBuffers( acceptCommittedBuffers );
        }

        RefreshCleanBuffers( transformations );
        if ( transformations.IsDefaultOrEmpty )
            return;
        foreach ( var transformation in transformations )
        {
            transformation.MapView( Workspace.ViewFor( BookSide.Revision, transformation.Path ) );
        }
    }

    private void RefreshCleanBuffers( ImmutableArray<SourceFileTransformation> transformations = default )
    {
        AcceptBuffers( () =>
        {
            foreach ( var buffer in Buffers.Where( b => b is { Modified: false, Side: BookSide.Revision } ) )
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
        using ( _acceptingBuffers.Enter() )
        {
            action();
        }
    }
}
