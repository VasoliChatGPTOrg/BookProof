namespace Vipl.BookProof.Findings;

/// <summary>A filtered Problems list keeps the identity of each occurrence, even when two rows display the same evidence.</summary>
public sealed class ProblemList( ProblemFindings results, FindingLevel? severity, ValidationRuleFamily? family, bool accessibilityOnly, Func<Finding, bool>? matches )
{
    private readonly ProblemFindings _results = results;

    public ImmutableArray<Finding> Items { get; } = [ .. results.Listed( severity, family, accessibilityOnly, matches ) ];

    public bool HasNavigableRows => Items.Any( CanStepTo );

    public int? Step( int selected, int direction ) =>
        FindingNavigation.Step( Items.Length, selected, direction, index => CanStepTo( Items[ index ] ) );

    private bool CanStepTo( Finding item ) => accessibilityOnly ? item is AccessibilityAuditFinding : item is ValidationFinding;

    /// <summary>Stay on the same occurrence during filtering. A new validation may inherit only unambiguous evidence in the same session.</summary>
    public int SelectionFrom( ProblemList previous, int selected )
    {
        if ( selected < 0 || selected >= previous.Items.Length )
            return - 1;

        var item = previous.Items[ selected ];
        if ( ReferenceEquals( RunOf( item ), previous.RunOf( item ) ) )
        {
            for ( var index = 0; index < Items.Length; index ++ )
            {
                if ( Items[ index ].Id == item.Id )
                    return index;
            }
            return - 1;
        }
        if ( item is not ValidationFinding validation || !_results.CanKeepSelectionFrom( previous._results ) )
            return - 1;

        return IndexOf( validation.Row );
    }

    private FindingsRun? RunOf( Finding item ) =>
        item is ValidationFinding ? _results.Validation?.Run : _results.Accessibility?.Run;

    /// <summary>Prefer the published row itself. When the check produced fresh rows, refuse to guess between equal copies.</summary>
    public int IndexOf( InspectionRow row )
    {
        var match = - 1;
        var ambiguous = false;
        for ( var index = 0; index < Items.Length; index ++ )
        {
            if ( Items[ index ] is not ValidationFinding finding || finding.Row != row )
                continue;
            if ( ReferenceEquals( finding.Row, row ) )
                return index;
            ambiguous |= match >= 0;
            match = index;
        }
        return ambiguous ? - 1 : match;
    }
}
