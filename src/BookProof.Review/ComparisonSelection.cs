namespace Vipl.BookProof.Review;

/// <summary>Capture the change and its original before analysis replaces the comparison.</summary>
public sealed record ComparisonSelection( Comparison? Previous, TextChange? Selected, Book? Original )
{
    public ( TextChange? Change, bool Lost ) Restore( ReviewProject project, Comparison? current )
    {
        var change = current is null ? null
            : Previous is not null ? RetainSelection( Previous, Selected, current )
            : current.Changes is [ var first, .. ] ? first : null;
        var lost = Selected is not null && change is null && Previous?.Options == project.Options && ReferenceEquals( Original, project.Before );
        return ( change, lost );
    }

    public static string Status( bool lost, Comparison? current ) => lost ? ReviewText.TheSelectedChangeNoLongerHasAUniqueOriginal
        : ControlsText.Format( ReviewText.ChangesLocalProcessing, current?.Changes.Count ?? 0 );

    private static TextChange? RetainSelection( Comparison previous, TextChange? selected, Comparison current )
    {
        if ( selected is null )
            return null;
        var exact = current.Changes.Where( c => c.Fingerprint == selected.Fingerprint ).ToArray();
        if ( exact.Length == 1 )
            return exact[ 0 ];
        if ( previous.Before.Text != current.Before.Text || previous.Options != current.Options )
            return null;
        var anchors = current.Changes.Where( c => c.BeforeStart == selected.BeforeStart && c.BeforeLength == selected.BeforeLength && c.BeforeText == selected.BeforeText ).ToArray();
        return anchors.Length == 1 ? anchors[ 0 ] : null;
    }
}
