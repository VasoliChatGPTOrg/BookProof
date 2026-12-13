using System.Collections.Immutable;
using Vipl.BookProof.Core;

namespace Vipl.BookProof.Automation;

/// <summary>The changed stage and selection in the resulting plan. After removal the selection may be empty.</summary>
public sealed record AutomationStageChange( AutomationPlan Plan, int Selected, AutomationStage Stage );

public sealed partial class AutomationSession
{
    public bool CanAddStage => Plan.Stages.Length < AutomationPlan.MaximumStages;

    /// <summary>The editor can outlive the view, the revision, or the plan that supplied its rules.</summary>
    public async Task<AutomationStageChange?> EditStageAsync( int? index, Func<AutomationStage?, Task<AutomationStage?>> edit )
    {
        if ( _session?.Project.After is not { } revision || Running || ( index is { } at ? !HasStage( at ) : !CanAddStage ) )
            return null;

        var original = Plan;
        var stage = index is { } position ? original.Stages[ position ] : null;
        var edited = await edit( stage );
        if ( edited is null || !ReferenceEquals( revision, _session?.Project.After ) || !ReferenceEquals( original, Plan ) || Running )
            return null;

        if ( stage is not null )
        {
            edited = edited with
            {
                Enabled = stage.Enabled,
                Scope = stage.Scope
            };
        }
        var stages = index is { } slot ? original.Stages.SetItem( slot, edited ) : original.Stages.Add( edited );
        return CommitStage( new( stages ), index ?? stages.Length - 1, edited );
    }

    public AutomationStageChange? MoveStage( int index, int step )
    {
        var target = index + step;
        if ( !HasStage( index ) || !HasStage( target ) || target == index )
            return null;
        return CommitStage( Plan.Moved( index, target ), target, Plan.Stages[ index ] );
    }

    public AutomationStageChange? ToggleStage( int index )
    {
        if ( !HasStage( index ) )
            return null;
        var plan = Plan.With( index, stage => stage with
        {
            Enabled = !stage.Enabled
        } );
        return CommitStage( plan, index, plan.Stages[ index ] );
    }

    public AutomationStageChange? ScopeStage( int index, IEnumerable<string> documents )
    {
        if ( !HasStage( index ) )
            return null;
        ImmutableArray<string> scope = [ .. documents.Order( StringComparer.Ordinal ) ];
        if ( Plan.Stages[ index ].Scope.SequenceEqual( scope ) )
            return null;
        var plan = Plan.With( index, stage => stage with
        {
            Scope = scope
        } );
        return CommitStage( plan, index, plan.Stages[ index ] );
    }

    public AutomationStageChange? RemoveStage( int index )
    {
        if ( !HasStage( index ) )
            return null;
        var stages = Plan.Stages.RemoveAt( index );
        return CommitStage( new( stages ), Math.Min( index, stages.Length - 1 ), Plan.Stages[ index ] );
    }

    private bool HasStage( int index ) => index >= 0 && index < Plan.Stages.Length;

    private AutomationStageChange? CommitStage( AutomationPlan plan, int selected, AutomationStage stage )
    {
        // Another view can write before its notification reaches this dispatcher.
        if ( _session is null || _saved != _session.Workspace.AutomationPlan )
            return null;
        Keep( plan );
        return ReferenceEquals( plan, Plan ) ? new( plan, selected, stage ) : null;
    }
}
