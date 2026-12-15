using Vipl.BookProof.Navigation;

namespace Vipl.BookProof.App.Search;

/// <summary>The rows and status lines the Find panel shows for source matches and for matching comparison changes.</summary>
internal static class FindResults
{
    internal static FindPanelResult[] SourceRows( SourceSearchResult result ) => [ .. result.Matches.Select( match => new FindPanelResult( match.Excerpt, Location( match ), match ) ) ];

    internal static ( string Title, string Detail ) ChangeLabel( TextChange change, TextScope scope ) =>
        ( change.BeforeText + " → " + change.AfterText, UiText.Format( UiText.FindChangeLocation, change.Number, change.Category, ChangeTypeText.Scope( scope ) ) );

    internal static FindPanelResult[] ChangeRows( IEnumerable<TextChange> changes, TextScope scope ) =>
        [ .. changes.Select( change =>
        {
            var ( title, detail ) = ChangeLabel( change, scope );
            return new FindPanelResult( title, detail, change );
        } ) ];

    /// <summary>The source, line and column of a match, with its Design block and offset when the match maps to one.</summary>
    internal static string Location( SourceSearchMatch match )
    {
        var document = match.Document;
        var location = UiText.Format( UiText.FindMatchLocation, document.Side, document.Path, match.Line, match.Column, document.ReadOnly ? ControlsText.ReadOnly : UiText.RevisionSource );
        if ( match.Selection?.Anchor is not { BlockIndex: { } block } anchor )
            return location;

        return location + UiText.Format( UiText.FindMatchBlockSuffix, block + 1, anchor.TextOffset + 1 );
    }

    /// <summary>The status line with target, count, truncation, mode, unmapped and unreadable counts and settings, and its detailed form.</summary>
    internal static ( string Status, string Details ) Summary( SearchSnapshot snapshot, int rows, bool rendered, SourceSearchOptions settings )
    {
        var result = snapshot.Result;
        var unreadable = snapshot.Skipped;
        var status = UiText.Format( UiText.FindResultsStatus,
            snapshot.Target,
            rows,
            result.Truncated ? "+" : "",
            rendered ? UiText.FindRenderedResultMode : UiText.FindRawResultMode );
        if ( result.Unmapped > 0 )
        {
            status += UiText.Format( UiText.FindUnmappedSuffix, result.Unmapped );
        }

        if ( unreadable.Count > 0 )
        {
            status += UiText.Format( rendered ? UiText.FindSkippedSuffix : UiText.FindUnreadableSuffix, unreadable.Count );
        }

        status += UiText.Format( UiText.FindSettingsSuffix, FindPanel.DescribeSettings( settings ) );
        return ( status, status + ( unreadable.Count > 0 ? "\n" + string.Join( "\n", unreadable ) : "" ) );
    }
}
