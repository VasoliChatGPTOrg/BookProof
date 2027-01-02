using Vipl.BookProof.Projects.Localization;

namespace Vipl.BookProof.Projects;

/// <summary>Draft updates, draft application and change correction as revision transactions.</summary>
public sealed partial class EditingSession
{
    public void UpdateDraft( SourceBuffer buffer, string source )
    {
        if ( !Buffers.Contains( buffer ) )
        {
            throw new InvalidOperationException( ProjectsErrors.BufferBelongsToAnotherSession );
        }

        buffer.Update( source, BookFor( buffer.Side )?.IsEpub == true );
    }

    public Task ApplyDraftsAsync( CancellationToken ct = default ) => ApplyDraftsAsync( null, ct );

    public Task ApplySelectedDraftsAsync( IReadOnlySet<string> paths, CancellationToken ct = default ) => ApplyDraftsAsync( paths, ct );

    /// <summary>Use the normal save policy without committing drafts, accepting baselines or advancing history.</summary>
    public async Task WriteProjectCopyAsync( Func<ReviewProject, Task> write, CancellationToken ct = default )
    {
        var copy = Project.CopyForSave();
        await ApplyDraftsAsync( null, ct, copy );
        await write( copy );
    }

    private async Task ApplyDraftsAsync( IReadOnlySet<string>? selected, CancellationToken ct, ReviewProject? copy = null )
    {
        var modified = Buffers
            .Where( b => b.Modified && ( selected is null || b.Side == BookSide.Revision && selected.Contains( b.Path ) ) )
            .Select( b => ( Buffer: b, b.Revision, b.Draft, b.Baseline ) )
            .ToArray();
        if ( selected is not null && modified.Length != selected.Count )
        {
            throw new BookOperationRefusedException( ProjectsErrors.TheRevisionChangedWhileApplyingDraftsRetryWithThe );
        }
        if ( modified.Length == 0 )
            return;
        var buffered = Buffers.Select( buffer => ( Buffer: buffer, buffer.Revision ) ).ToArray();
        var after = Project.After ?? throw new BookOperationRefusedException( ProjectsErrors.OpenARevisionFirst );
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
            var normalized = DocumentStylePolicy.Current is { } policy
                ? await policy.PrepareAsync( applied, styleInputs, profile, ct ).ConfigureAwait( false )
                : new PreparedDraft( applied, [] );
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
            throw new BookOperationRefusedException( ProjectsErrors.TheRevisionChangedWhileApplyingDraftsRetryWithThe );
        }

        // A newer draft still commits the original captured sources, with their original rules intact.
        // Optional cleanup is adopted only when every captured buffer remains current.
        var current = buffered.Length == Buffers.Count && buffered.All( entry => entry.Buffer.Revision == entry.Revision );
        var committed = current ? staged.Normalized : staged.Raw;
        var transformations = current ? staged.Transformations : [];
        if ( copy is not null )
        {
            copy.ReplaceBook( BookSide.Revision, committed.Book );
            copy.ReplaceReviewed( committed.Reviewed );
            foreach ( var change in transformations )
            {
                change.MapView( copy.Workspace.ViewFor( BookSide.Revision, change.Path ) );
            }
            return;
        }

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

    /// <summary>Adopts the staged content and its matching review decisions as one history transaction.</summary>
    private void CommitRevision( Snapshot snapshot, PreparedRevision staged, Action? acceptCommittedBuffers = null,
        ImmutableArray<SourceFileTransformation> transformations = default, ProjectSections? sections = null, MovedContent? content = null )
    {
        if ( sections is not null )
        {
            snapshot = snapshot with
            {
                Sections = Project.Sections
            };
            Project.Sections = sections;
        }
        _history.Push( snapshot with
        {
            Move = content?.Move.Reversed
        } );
        var marked = MarkedClosedText();
        Project.ReplaceBook( BookSide.Revision, staged.Book );
        Project.ReplaceReviewed( staged.Reviewed );
        FollowContent( content );
        FollowClosedText( marked );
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
