using System.Runtime.CompilerServices;

namespace Vipl.BookProof.Core;

/// <summary>
/// Owns the current findings of every source for each editing session. A run starts with <see cref="Begin"/> and its
/// immutable result is accepted by <see cref="Publish"/> only while it is still the latest run of its source and context and
/// its book and any drafts it checked are still current; a cancelled, late or outdated run leaves the published result in
/// place. The Review table, the Validation ribbon, navigation, counters, corrections and the accessibility audit read the
/// same snapshots from here. Each session is an independent context, held weakly so a closed session takes its results along.
/// The registry is used on the UI thread; snapshots and runs are immutable, so workers only ever receive or return copies.
/// </summary>
public sealed class FindingsRegistry
{
    /// <summary>The latest run and the published result of one source in one context.</summary>
    private sealed class SourceState
    {
        internal FindingsRun? Latest { get; set; }
        internal FindingsRunState State { get; set; } = FindingsRunState.Completed;
        internal FindingsSnapshot? Published { get; set; }
    }

    private readonly ConditionalWeakTable<EditingSession, Dictionary<FindingSource, SourceState>> _contexts = new();
    private static long _runs;

    /// <summary>Raised on the UI thread after the published result of a source changed.</summary>
    public event Action<EditingSession, FindingSource>? Changed;

    /// <summary>Starts a run of <paramref name="source"/> for its input; any earlier run of the same source and context is superseded.</summary>
    public FindingsRun Begin( FindingSource source, FindingsInput input )
    {
        var state = StateOf( input.Context, source );
        if ( state is { Latest: not null, State: FindingsRunState.Running } )
        {
            state.State = FindingsRunState.Superseded;
        }
        var run = new FindingsRun( source, input, Interlocked.Increment( ref _runs ) );
        state.Latest = run;
        state.State = FindingsRunState.Running;
        return run;
    }

    /// <summary>
    /// Publishes the result of <paramref name="snapshot"/>'s run when that run is still the latest of its source and context,
    /// was not cancelled, and checked the current book and draft inputs. Committed validation can finish while a draft
    /// changes, provided it does not replace a result of a newer version. Returns whether the result was published.
    /// </summary>
    public bool Publish( FindingsSnapshot snapshot )
    {
        var run = snapshot.Run;
        var state = StateOf( run.Input.Context, run.Source );
        if ( !ReferenceEquals( state.Latest, run ) || state.State != FindingsRunState.Running ||
            !run.Input.IsCurrent( run.Source ) || OlderThanPublished( state.Published, run.Input ) )
        {
            if ( ReferenceEquals( state.Latest, run ) && state.State == FindingsRunState.Running )
            {
                state.State = FindingsRunState.Superseded;
            }
            return false;
        }
        state.State = snapshot.Failure is null ? FindingsRunState.Completed : FindingsRunState.Failed;
        state.Published = snapshot;
        Changed?.Invoke( run.Input.Context, run.Source );
        return true;
    }

    /// <summary>Marks the run cancelled when it is the latest; its result can no longer be published and the last result stays.</summary>
    public void Cancel( FindingsRun run ) => FinishWithoutResult( run, FindingsRunState.Cancelled );

    /// <summary>Marks a failed run without replacing the last published result.</summary>
    public void Fail( FindingsRun run ) => FinishWithoutResult( run, FindingsRunState.Failed );

    private void FinishWithoutResult( FindingsRun run, FindingsRunState outcome )
    {
        var state = StateOf( run.Input.Context, run.Source );
        if ( ReferenceEquals( state.Latest, run ) && state.State == FindingsRunState.Running )
        {
            state.State = outcome;
        }
    }

    /// <summary>
    /// Replaces the current result with a new snapshot of the same run, such as one that records a resolution. Refused when
    /// <paramref name="current"/> is no longer the published result, so a decision about an outdated result is never recorded.
    /// </summary>
    public bool Revise( FindingsSnapshot current, FindingsSnapshot revised )
    {
        var state = StateOf( current.Input.Context, current.Source );
        if ( !ReferenceEquals( state.Published, current ) || !ReferenceEquals( revised.Run, current.Run ) || !current.Input.CanAct( current.Source ) )
            return false;
        state.Published = revised;
        Changed?.Invoke( current.Input.Context, current.Source );
        return true;
    }

    /// <summary>Removes the published result of a source, for example when its feature turns off; a running run is cancelled.</summary>
    public void Withdraw( EditingSession context, FindingSource source )
    {
        var state = StateOf( context, source );
        if ( state.State == FindingsRunState.Running )
        {
            state.State = FindingsRunState.Cancelled;
        }
        if ( state.Published is null )
            return;
        state.Published = null;
        Changed?.Invoke( context, source );
    }

    /// <summary>The published result of a source in a context, or null when it has none.</summary>
    public FindingsSnapshot? Current( EditingSession context, FindingSource source ) => StateOf( context, source ).Published;

    /// <summary>Where the latest run of a source in a context stands.</summary>
    public FindingsRunState RunState( EditingSession context, FindingSource source ) => StateOf( context, source ).State;

    /// <summary>Whether the finding belongs to a published result whose source is still current.</summary>
    public bool IsCurrent( EditingSession context, Finding finding ) => PublishedFinding( context, finding.Id ) is not null;

    /// <summary>Whether the context still publishes this result and its source has not changed.</summary>
    public bool IsCurrent( EditingSession context, FindingsSnapshot snapshot ) =>
        ReferenceEquals( Current( context, snapshot.Source ), snapshot ) && snapshot.Input.CanAct( snapshot.Source );

    /// <summary>The counts of the open findings of every published result in a context, or of one source.</summary>
    public FindingCounts Counts( EditingSession context, FindingSource? source = null ) => FindingCounts.For(
        Enum.GetValues<FindingSource>()
            .Where( candidate => source is null || candidate == source )
            .Select( candidate => Current( context, candidate ) )
            .OfType<FindingsSnapshot>()
            .Where( snapshot => snapshot.Failure is null )
            .SelectMany( snapshot => snapshot.Open )
            .Select( finding => finding.Severity ) );

    /// <summary>
    /// Whether a correction or an ignore of <paramref name="finding"/> may start from <paramref name="target"/>: only the
    /// editable revision of the session that owns the current result accepts one. The latest resolution of the finding
    /// applies even when the caller holds a row from before it was resolved. Returns the first refusal, or null.
    /// </summary>
    public FindingRefusal? Refusal( EditingSession context, Finding finding, FindingTarget target, FindingAction action ) =>
        PublishedFinding( context, finding.Id ) is { } published ? FindingCapability.Refusal( published, target, action ) :
            FindingCapability.TargetRefusal( target ) ?? FindingRefusal.Stale;

    private Finding? PublishedFinding( EditingSession context, FindingId id )
    {
        if ( Current( context, id.Source ) is not { } result || result.Run.Number != id.Run ||
            id.Ordinal < 0 || id.Ordinal >= result.Findings.Length || !result.Input.CanAct( result.Source ) )
            return null;
        var finding = result.Findings[ id.Ordinal ];
        return finding.Id == id ? finding : null;
    }

    private static bool OlderThanPublished( FindingsSnapshot? published, FindingsInput input ) => published is not null &&
        ReferenceEquals( published.Input.Revision, input.Revision ) && input.DraftVersion < published.Input.DraftVersion;

    private SourceState StateOf( EditingSession context, FindingSource source )
    {
        var states = _contexts.GetValue( context, _ => [] );
        if ( states.TryGetValue( source, out var state ) )
            return state;
        state = new();
        states[ source ] = state;
        return state;
    }
}
