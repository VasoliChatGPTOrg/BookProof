using System.Runtime.CompilerServices;

namespace Vipl.BookProof.Findings;

/// <summary>A workspace keeps the entered text and category identity independently of the translated controls.</summary>
public readonly record struct ProblemFilters( FindingLevel? Severity, ValidationRuleFamily? Family, bool AccessibilityOnly, string? Search )
{
    public ProblemList Apply( ProblemFindings results, Func<Finding, string, bool> matches )
    {
        var query = Search?.Trim();
        return new( results, Severity, Family, AccessibilityOnly, string.IsNullOrEmpty( query ) ? null : finding => matches( finding, query ) );
    }
}

/// <summary>Remembers the filters of each built-in and custom workspace without retaining closed projects.</summary>
public sealed class ProblemFilterHistory
{
    private readonly ConditionalWeakTable<WorkspaceState, Dictionary<( WorkspaceKind Kind, string? CustomId ), ProblemFilters>> _saved = new();
    private ( WorkspaceState State, WorkspaceKind Kind, string? CustomId )? _current;

    /// <summary>Return null when the panel can stay as it is. A first visit after switching restores unfiltered results.</summary>
    public ProblemFilters? SwitchTo( WorkspaceState state, string? customId, ProblemFilters displayed )
    {
        var next = ( State: state, Kind: state.ActiveWorkspace, CustomId: customId );
        var previous = _current;
        if ( previous == next )
            return null;

        _current = next;
        if ( previous is not { } leaving )
            return null;

        _saved.GetValue( leaving.State, static _ => [] )[ ( leaving.Kind, leaving.CustomId ) ] = displayed;
        return _saved.TryGetValue( state, out var saved ) ? saved.GetValueOrDefault( ( next.Kind, customId ) ) : new ProblemFilters();
    }
}
