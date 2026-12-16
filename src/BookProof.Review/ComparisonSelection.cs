namespace Vipl.BookProof.Review;

/// <summary>Capture the change and its original before analysis replaces the comparison.</summary>
public sealed record ComparisonSelection( Comparison? Previous, TextChange? Selected, Book? Original )
{
    public ( TextChange? Change, bool Lost ) Restore( ReviewProject project, Comparison? current )
    {
        var change = current is null ? null
            : Previous is not null ? ComparisonEngine.RetainSelection( Previous, Selected, current )
            : current.Changes is [ var first, .. ] ? first : null;
        var lost = Selected is not null && change is null && Previous?.Options == project.Options && ReferenceEquals( Original, project.Before );
        return ( change, lost );
    }

    public static string Status( bool lost, Comparison? current ) => lost ? ReviewText.TheSelectedChangeNoLongerHasAUniqueOriginal
        : ControlsText.Format( ReviewText.ChangesLocalProcessing, current?.Changes.Count ?? 0 );
}
