namespace Vipl.BookProof.App.Review;

/// <summary>Localized locations shared by change cards and the view-only overview.</summary>
internal static class ChangeDescriptions
{
    internal static string Location( Comparison? comparison, TextChange change, BookSide side )
    {
        var original = side == BookSide.Original;
        var projection = original ? comparison?.Before : comparison?.After;
        var start = original ? change.BeforeStart : change.AfterStart;
        var block = projection?.BlockAt( start );
        var file = System.IO.Path.GetFileName( block?.Document ?? "" );
        var part = string.IsNullOrEmpty( block?.Label ) ? block?.Kind ?? UiText.Text : block.Label;
        if ( projection?.LocationAt( start ) is not { } location )
            return UiText.Format( UiText.TwoPartDetail, file, part );
        var detail = UiText.Format( UiText.ChangeParagraphDetail, file, part, location.Paragraph );
        if ( location.Line is { } line )
        {
            detail += UiText.Format( UiText.ChangeLineSuffix, line );
        }

        return location.Page is { } page ? detail + UiText.Format( UiText.ChangePageSuffix, page ) : detail;
    }

    internal static string Overview( Comparison comparison, TextChange change, bool reviewed ) => UiText.Format( UiText.ChangeOverviewSelection,
        change.Number,
        comparison.Changes.Count,
        UiText.Caption( change.Category ),
        reviewed ? UiText.ChangeReviewedState : UiText.ChangePendingState,
        Location( comparison, change, BookSide.Original ),
        Location( comparison, change, BookSide.Revision ) );
}
