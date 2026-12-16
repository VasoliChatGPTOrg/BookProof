using Vipl.BookProof.Core;
using Vipl.BookProof.DocumentNavigation;
using Vipl.BookProof.Navigation.Localization;
using Vipl.BookProof.UI.Localization;

namespace Vipl.BookProof.Navigation.Tests;

internal sealed partial class NavigationSuite
{
    private async Task SummaryChecks()
    {
        // cdcfcca8 and #648. A view-scoped snapshot must retain the target, completeness and settings in the status.
        // Moved here from the integrated GUI suite with the Find panel (#649): the summary needs no window.
        await Test( "Find summaries report target count truncation mode unmapped and unreadable sources before the active settings",
            () =>
        {
            var settings = new SourceSearchOptions( MatchCase: true );
            var described = ControlsText.Format( NavigationText.FindSettingsSuffix, FindPanel.DescribeSettings( settings ) );
            var snapshot = new SearchSnapshot( new EditingSession(), new Dictionary<BookSide, Book>(), new SourceSearchResult( [], true )
            {
                Unmapped = 2
            }, "Revision", [ "cover.xhtml" ] );

            var ( status, details ) = FindResults.Summary( snapshot, 3, false, settings );
            var expected = ControlsText.Format( NavigationText.FindResultsStatus, "Revision", 3, "+", NavigationText.FindRawResultMode )
                + ControlsText.Format( NavigationText.FindUnmappedSuffix, 2 ) + ControlsText.Format( NavigationText.FindUnreadableSuffix, 1 ) + described;
            Check( status == expected && details == expected + "\ncover.xhtml" );

            var ( rendered, renderedDetails ) = FindResults.Summary( snapshot with
            {
                Result = new SourceSearchResult( [], false ),
                Skipped = []
            }, 0, true, settings );
            Check( rendered == renderedDetails &&
                   rendered == ControlsText.Format( NavigationText.FindResultsStatus, "Revision", 0, "", NavigationText.FindRenderedResultMode ) + described );
            return Task.CompletedTask;
        } );
    }
}
