using Vipl.BookProof.DocumentNavigation;

namespace Vipl.BookProof.Navigation;

/// <summary>The rows and status lines the Find panel shows for source matches and for matching comparison changes.</summary>
public static class FindResults
{
    public static FindPanelResult[] SourceRows( SourceSearchResult result ) => [ .. result.Matches.Select( match => new FindPanelResult( match.Excerpt, Location( match ), match ) ) ];

    /// <summary>Rows for results that are not source matches, such as comparison changes; their owner labels them.</summary>
    public static FindPanelResult[] Rows<T>( IEnumerable<T> targets, Func<T, ( string Title, string Detail )> label ) where T : notnull =>
        [ .. targets.Select( target =>
        {
            var ( title, detail ) = label( target );
            return new FindPanelResult( title, detail, target );
        } ) ];

    /// <summary>The source, line and column of a match, with its Design block and offset when the match maps to one.</summary>
    public static string Location( SourceSearchMatch match )
    {
        var document = match.Document;
        var location = ControlsText.Format( NavigationText.FindMatchLocation,
            document.Side == BookSide.Original ? ControlsText.Original : ControlsText.Revision,
            document.Path,
            match.Line,
            match.Column,
            document.ReadOnly ? ControlsText.ReadOnly : NavigationText.RevisionSource );
        if ( match.Selection?.Anchor is not { BlockIndex: { } block } anchor )
            return location;

        return location + ControlsText.Format( NavigationText.FindMatchBlockSuffix, block + 1, anchor.TextOffset + 1 );
    }

    /// <summary>The status line with target, count, truncation, mode, unmapped and unreadable counts and settings, and its detailed form.</summary>
    public static ( string Status, string Details ) Summary( SearchSnapshot snapshot, int rows, bool rendered, SourceSearchOptions settings )
    {
        var result = snapshot.Result;
        var unreadable = snapshot.Skipped;
        var status = ControlsText.Format( NavigationText.FindResultsStatus,
            snapshot.Target,
            rows,
            result.Truncated ? "+" : "",
            rendered ? NavigationText.FindRenderedResultMode : NavigationText.FindRawResultMode );
        if ( result.Unmapped > 0 )
        {
            status += ControlsText.Format( NavigationText.FindUnmappedSuffix, result.Unmapped );
        }

        if ( unreadable.Count > 0 )
        {
            status += ControlsText.Format( rendered ? NavigationText.FindSkippedSuffix : NavigationText.FindUnreadableSuffix, unreadable.Count );
        }

        status += ControlsText.Format( NavigationText.FindSettingsSuffix, FindPanel.DescribeSettings( settings ) );
        return ( status, status + ( unreadable.Count > 0 ? "\n" + string.Join( "\n", unreadable ) : "" ) );
    }
}
