using System.Collections.Immutable;
using Vipl.BookProof.Core;
using Vipl.BookProof.Modules;

namespace Vipl.BookProof.Automation;

/// <summary>The plan and counts that can be reported after the editors refresh.</summary>
public readonly record struct AutomationApplyResult( AutomationPlan Plan, int Stages, int Files );

public sealed partial class AutomationSession
{
    private readonly LatestOperation _apply = new();

    /// <summary>Convert visible row indices to the one-based stage numbers in execution order.</summary>
    public ImmutableArray<int> ChosenStages( IEnumerable<int> selectedRows )
    {
        if ( Preview is not { } preview )
            return [];
        var rows = selectedRows.ToHashSet();
        return [ .. preview.Stages.Where( stage => stage.Ran && rows.Contains( stage.Number - 1 ) ).Select( stage => stage.Number ) ];
    }

    /// <summary>Only the shown plan can commit. A subset reruns in Core before the single undo transaction.</summary>
    public async Task<AutomationApplyResult?> ApplyAsync( IEnumerable<int> selectedRows, CancellationToken ct = default )
    {
        if ( _session is not { } session || Preview is not { Refusal: null } preview || _apply.IsRunning )
            return null;
        var chosen = ChosenStages( selectedRows );
        if ( chosen.IsEmpty || !ReferenceEquals( Preview, preview ) )
            return null;

        using var work = _apply.Begin();
        using var linked = CancellationTokenSource.CreateLinkedTokenSource( ct, work.Token );
        var every = chosen.Length == preview.Stages.Count( stage => stage.Ran );
        var plan = Plan;
        try
        {
            var written = await session.ApplyAutomationAsync( preview, every ? null : chosen, linked.Token );
            // Core publishes the committed revision before returning. That change also retires the preview.
            if ( !HasCurrentPlan || !ReferenceEquals( plan, Plan ) )
                return null;
            Applied( preview );
            return new( plan, chosen.Length, written.Length );
        }
        catch ( OperationCanceledException ) when ( work.Token.IsCancellationRequested )
        {
            return null;
        }
        catch ( BookOperationRefusedException ) when ( !work.IsCurrent || !HasCurrentPlan )
        {
            return null;
        }
    }
}
