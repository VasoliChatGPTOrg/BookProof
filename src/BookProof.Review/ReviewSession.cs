using Vipl.BookProof.Core;
using Vipl.BookProof.Modules;

namespace Vipl.BookProof.Review;

/// <summary>Live input from a view. Only a preview, never a lazy view enumeration, survives the confirmation dialog.</summary>
public sealed record ReviewQueue( Comparison? Comparison,
    bool IsCurrent,
    TextChange? Focus,
    string? Correction,
    int Filter,
    string Query,
    int VisibleCount,
    IEnumerable<TextChange> Visible,
    IEnumerable<TextChange> Selected,
    int SelectedIndex = - 1 )
{
    internal ComparedFile? CurrentFile => Focus is null ? null : Comparison?.FileOf( Focus );

    internal IEnumerable<TextChange> Candidates( ReviewBatchScope scope )
    {
        if ( scope != ReviewBatchScope.SelectedChanges )
            return Visible;

        var selected = Selected.Select( change => change.Fingerprint ).ToHashSet( StringComparer.Ordinal );
        return Visible.Where( change => selected.Contains( change.Fingerprint ) );
    }

    public string? Unavailable( ReviewBatchScope scope, Func<string, string> text )
    {
        if ( Comparison is null || Comparison.Changes.Count == 0 || scope != ReviewBatchScope.WholeBook && VisibleCount == 0 )
            return text( "NoChangesMatchTheCurrentFilters" );
        if ( !IsCurrent )
            return text( "ReviewBatchChanged" );

        return scope switch
        {
            ReviewBatchScope.SelectedFile when CurrentFile is null => text( "ReviewBatchSelectFile" ),
            ReviewBatchScope.SelectedChanges when !Candidates( scope ).Any() => text( "ReviewBatchSelectChanges" ),
            _ => Focus is not null && Correction != Focus.AfterText ? text( "ReviewBatchPendingCorrection" ) : null
        };
    }
}

/// <summary>Bind the approved decisions to their comparison, filter, file or selection and ordered targets.</summary>
public sealed class ReviewApproval
{
    private readonly ReviewSession _owner;
    private readonly Comparison _comparison;
    private readonly int _filter;
    private readonly string _query;

    internal ReviewApproval( ReviewSession owner, ReviewQueue queue, Comparison comparison, ReviewBatchPreview preview )
    {
        _owner = owner;
        _comparison = comparison;
        _filter = queue.Filter;
        _query = queue.Query;
        Preview = preview;
    }

    public ReviewBatchPreview Preview { get; }

    internal bool Matches( ReviewSession owner, ReviewQueue queue )
    {
        if ( !ReferenceEquals( _owner, owner ) || !ReferenceEquals( _comparison, queue.Comparison ) ||
            _filter != queue.Filter || _query != queue.Query )
            return false;

        var targets = Preview.Targets.Select( target => target.Change );
        return Preview.Scope switch
        {
            ReviewBatchScope.WholeBook => true,
            ReviewBatchScope.SelectedFile => queue.CurrentFile == Preview.File &&
                targets.SequenceEqual( queue.Visible.Where( change => _comparison.FileOf( change ) == Preview.File ) ),
            ReviewBatchScope.VisibleQueue => targets.SequenceEqual( queue.Visible ),
            ReviewBatchScope.SelectedChanges => targets.SequenceEqual( queue.Candidates( Preview.Scope ) ),
            _ => false
        };
    }
}

public sealed class ReviewSession : ISessionParticipant<EditingSession>
{
    private EditingSession? _session;

    void ISessionParticipant<EditingSession>.Activate( EditingSession session ) => _session = session;

    internal WorkspaceState? Workspace => _session?.Workspace;

    internal EditingSession? ComparisonSession =>
        _session is { Project: { Before: not null, After: not null } } ? _session : null;

    internal bool Active => _session is not null;

    internal string? CorrectionBlocked => _session is { } session ? DraftPolicy.RevisionChangeBlocked( session.Buffers ) : null;

    void ISessionParticipant<EditingSession>.OnChanged()
    {
        // Approval is checked against the live edit version immediately before committing.
    }

    public void Dispose() => _session = null;

    public ReviewApproval? Prepare( ReviewQueue queue, ReviewBatchScope scope )
    {
        if ( _session is not { } session || queue.Comparison is not { } comparison || queue.Unavailable( scope, key => key ) is not null )
            return null;
        var preview = session.PreviewAcceptBatch( comparison, queue.Candidates( scope ), scope, queue.CurrentFile );
        return new( this, queue, comparison, preview );
    }

    public async Task<ReviewBatchResult?> AcceptAsync( ReviewApproval approval, ReviewQueue current, CancellationToken token = default )
    {
        if ( _session is not { } session || session.ChangeVersion != approval.Preview.Version ||
            current.Unavailable( approval.Preview.Scope, key => key ) is not null || !approval.Matches( this, current ) )
            return null;
        return await session.AcceptBatchAsync( approval.Preview, token );
    }
}
