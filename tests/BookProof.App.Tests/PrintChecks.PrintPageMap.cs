using Avalonia.Automation;
using Vipl.BookProof.Core.Localization;
using Vipl.BookProof.PrintModel.Localization;

namespace Vipl.BookProof.App.Tests;

public sealed partial class PrintChecks
{
    // Issue #590 ("Define safe pageMap format", "native UI"; inspector problems at the field per #443): the page map is a
    // multi-line field of the running matter that the print applies; each statement it leaves out is listed under the field
    // as it is typed and read with the field's status by assistive technology, and the list goes once the map is corrected.
    [ AvaloniaFact( DisplayName = "The running matter page map field takes several lines, lists the statements the print leaves out under it and clears them once corrected" ) ]
    public void PrintPageMapInspector()
    {
        var ( studio, untouched, panel ) = OpenUnstyledPrintInspector( "print-page-numbering" );
        var map = ( TextBox ) panel.Editor( "pageMap" )!;
        Assert.True( panel.ShownCategory == PrintSettingCategory.RunningMatter && map.AcceptsReturn && panel.ProblemsOf( "pageMap" ) is null && PrintSettingRegistry.Find( "pageMap" ) is { Printed: true },
            "The page map is not a multi-line running matter field the print applies" );

        map.Text = "1-4 = i\n5- = 1\n3 = A-1\nodd heder = {title}";
        Dispatcher.UIThread.RunJobs();
        var problems = string.Join( Environment.NewLine, ErrorText.Format( PrintModelText.PrintPageMapRangeOverlaps, 3, "3" ),
            ErrorText.Format( PrintModelText.PrintPageMapStatementNotUnderstood, 4, "odd heder = {title}" ) );
        Assert.True( panel.ProblemsOf( "pageMap" ) == problems && AutomationProperties.GetItemStatus( map )?.EndsWith( ErrorText.Format( PrintModelText.PrintPageMapStatementNotUnderstood, 4, "odd heder = {title}" ), StringComparison.Ordinal ) == true,
            "The statements the page map leaves out are not listed under its field: " + panel.ProblemsOf( "pageMap" ) );

        map.Text = "1-4 = i\n5- = 1\nodd header = {title}\nalign = outside";
        Dispatcher.UIThread.RunJobs();
        Assert.True( panel.ProblemsOf( "pageMap" ) is null && PrintProfiles.Value( panel.Profile, "pageMap" ).Text == "1-4 = i\n5- = 1\nodd header = {title}\nalign = outside",
            "A corrected page map still lists problems or was not stored in the profile" );
        ClosePrintSession( studio, untouched, "A page map" );
    }
}
