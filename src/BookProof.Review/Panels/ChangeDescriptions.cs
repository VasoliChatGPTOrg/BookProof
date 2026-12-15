namespace Vipl.BookProof.Review;

/// <summary>Localized locations shared by change cards and the view-only overview.</summary>
public static class ChangeDescriptions
{
    public static string Location( Comparison? comparison, TextChange change, BookSide side )
    {
        var original = side == BookSide.Original;
        var projection = original ? comparison?.Before : comparison?.After;
        var start = original ? change.BeforeStart : change.AfterStart;
        var block = projection?.BlockAt( start );
        var file = Path.GetFileName( block?.Document ?? "" );
        var part = string.IsNullOrEmpty( block?.Label ) ? block?.Kind ?? ControlsText.Text : block.Label;
        if ( projection?.LocationAt( start ) is not { } location )
            return ControlsText.Format( ControlsText.TwoPartDetail, file, part );
        var detail = ControlsText.Format( ReviewText.ChangeParagraphDetail, file, part, location.Paragraph );
        if ( location.Line is { } line )
        {
            detail += ControlsText.Format( ReviewText.ChangeLineSuffix, line );
        }

        return location.Page is { } page ? detail + ControlsText.Format( ReviewText.ChangePageSuffix, page ) : detail;
    }

    public static string Overview( Comparison comparison, TextChange change, bool reviewed ) => ControlsText.Format( ReviewText.ChangeOverviewSelection,
        change.Number,
        comparison.Changes.Count,
        ChangeTypeText.Caption( change.Category ),
        reviewed ? ReviewText.ChangeReviewedState : ReviewText.ChangePendingState,
        Location( comparison, change, BookSide.Original ),
        Location( comparison, change, BookSide.Revision ) );

    /// <summary>The title and location line of a change among search results.</summary>
    public static ( string Title, string Detail ) SearchLabel( TextChange change, TextScope scope ) =>
        ( change.BeforeText + " → " + change.AfterText,
            ControlsText.Format( ReviewText.FindChangeLocation, change.Number, ChangeTypeText.Caption( change.Category ), ChangeTypeText.Scope( scope ) ) );
}
