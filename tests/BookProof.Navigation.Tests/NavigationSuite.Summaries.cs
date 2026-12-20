using Vipl.BookProof.Core;
using Vipl.BookProof.DocumentNavigation;
using Vipl.BookProof.Navigation.Localization;
using Vipl.BookProof.UI.Localization;
using Xunit;

namespace Vipl.BookProof.Navigation.Tests;

public sealed partial class NavigationSuite
{
    // cdcfcca8 and #648. A view-scoped snapshot must retain the target, completeness and settings in the status.
    // Moved here from the integrated GUI suite with the Find panel (#649): the summary needs no window.
    [ Fact( DisplayName = "Find summaries report target count truncation mode unmapped and unreadable sources before the active settings" ) ]
    public void DescribesFindResults()
    {
        var settings = new SourceSearchOptions( MatchCase: true );
        var described = ControlsText.Format( NavigationText.FindSettingsSuffix, FindPanel.DescribeSettings( settings ) );
        var snapshot = new SearchSnapshot( new EditingSession(), new Dictionary<BookSide, Book>(), new SourceSearchResult( [], true )
        {
            Unmapped = 2
        }, "Revision", [ "cover.xhtml" ] );
        var ( status, details ) = FindResults.Summary( snapshot, 3, false, settings );
        var expected = ControlsText.Format( NavigationText.FindResultsStatus, "Revision", 3, "+", NavigationText.FindRawResultMode ) + ControlsText.Format( NavigationText.FindUnmappedSuffix, 2 ) + ControlsText.Format( NavigationText.FindUnreadableSuffix, 1 ) + described;
        Assert.True( status == expected && details == expected + "\ncover.xhtml" );
        var ( rendered, renderedDetails ) = FindResults.Summary( snapshot with
        {
            Result = new SourceSearchResult( [], false ),
            Skipped = []
        }, 0, true, settings );
        Assert.True( rendered == renderedDetails && rendered == ControlsText.Format( NavigationText.FindResultsStatus, "Revision", 0, "", NavigationText.FindRenderedResultMode ) + described );
    }
}
