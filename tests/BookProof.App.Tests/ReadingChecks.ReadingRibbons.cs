using Avalonia.Controls.Primitives;
using Avalonia.Media;

namespace Vipl.BookProof.App.Tests;

public sealed partial class ReadingChecks
{
    /// <summary>
    /// Shared by the Reading ribbon (#441) and reading column (#434) tests: the reading preferences are the reader's, so following
    /// the book again before closing leaves no trace for the next test.
    /// </summary>
    private static void CloseFollowingBook( StudioWindow studio )
    {
        studio.DialogAnswers.Reading = ( _, _ ) => Task.FromResult<ReadingPreferences?>( new() );
        Execute( studio, "reading-settings" );
        studio.CloseTestSession();
    }

    // Issue #441 (V17 Reading and Annotations ribbons in the Reading workspace; compact two-row icon grids, direct font/spacing/
    // width/color/margin controls with active states; desktop, tablet and phone widths with no control overlap; no renderer or
    // annotation engine of their own): the ribbons place the existing reading, bookmark, source-page, dictionary, annotation and
    // ink commands, their fields choose the same reading preferences and annotation display as the dialogs, and the chapter
    // commands move through the spine without changing the book.
    [ AvaloniaFact( DisplayName = "The Reading workspace shows the Reading and Annotations ribbons whose fields set the reading preferences and annotation display, whose chapter commands follow the spine, and which fit from 480 to 1440 DIP" ) ]
    public void ReadingRibbons()
    {
        var studio = OpenNavigationRevision();
        studio.ActivateBookSource( BookSide.Revision, "book.xhtml" );
        Execute( studio, "view-design", "workspace-reading" );
        ResizeStudio( studio, 1440 );
        var revision = Snapshot( studio.Session.Project.After! );
        // The header keeps its tab order (#470), so the two new ribbons follow View; the workspace opens on Reading.
        Assert.True( Shown().Order().SequenceEqual( [ StudioRibbonTab.View, StudioRibbonTab.Reading, StudioRibbonTab.Annotations ] )
            && Equals( ( studio.Ribbon.SelectedItem as TabItem )?.Tag, StudioRibbonTab.Reading ),
            "Reading does not open on its Reading ribbon with Annotations and View: " + string.Join( ", ", Shown() ) );
        // #646: Reading retains its own placement after the dictionary module takes ownership of the command.
        Assert.True( CommandControls<Button>( studio, "dictionary-lookup", StudioRibbonTab.Reading ).Count() == 1,
            "Reading lost its dictionary lookup control" );

        // The fields choose the reading preferences that the settings dialog then shows, and each shows the value in use.
        Find<ComboBox>( studio, "ReadingFontField" ).SelectedIndex = 1;
        Find<NumericUpDown>( studio, "ReadingScaleField" ).Value = 120;
        Find<NumericUpDown>( studio, "ReadingLeadingField" ).Value = 2;
        Find<NumericUpDown>( studio, "ReadingWidthField" ).Value = 640;
        Execute( studio, "reading-justify" );
        Dispatcher.UIThread.RunJobs();
        Assert.True( Current() == new ReadingPreferences( Font: ReadingFont.Serif, Scale: 1.2, Leading: 2, Width: 640, Alignment: TextAlignment.Justify ),
            "The reading fields did not choose the reading preferences: " + Current() );
        Assert.True( studio.Commands[ "reading-justify" ].OfType<ToggleButton>().All( toggle => toggle.IsChecked == true ), "Justify does not show that it is on" );

        // A color swatch chooses the color of the next mark, and the margin fields set the note margins.
        // #646 and #632 extend #441 (199af93d). Only the four colors accepted by persistence have commands.
        Assert.False( studio.HandlesCommand( "annotation-color:other" ) );
        Execute( studio, "annotation-color:green" );
        Find<ComboBox>( studio, "AnnotationMarginSideField" ).SelectedIndex = 1;
        Find<NumericUpDown>( studio, "AnnotationMarginWidthField" ).Value = 240;
        Dispatcher.UIThread.RunJobs();
        Assert.True( studio.State.AnnotationDisplay is { Color: "green", Margin: AnnotationMargin.Left, MarginWidth: 240 }
            && studio.Commands[ "annotation-color:green" ].OfType<ToggleButton>().All( toggle => toggle.IsChecked == true )
            && studio.Commands[ "annotation-color:yellow" ].OfType<ToggleButton>().All( toggle => toggle.IsChecked != true ),
            "The swatch or margin fields did not set the annotation display: " + studio.State.AnnotationDisplay );

        // Chapter commands follow the spine and stop at either end with a status instead of wrapping.
        var spine = studio.Session.Project.After!.Documents.Select( document => document.Path ).ToArray();
        Execute( studio, "read-last" );
        Assert.True( studio.State.ActivePath == spine[ ^ 1 ], "End of book did not open the last spine document: " + studio.State.ActivePath );
        Execute( studio, "read-next-chapter" );
        Assert.True( studio.State.ActivePath == spine[ ^ 1 ] && studio.GlobalStatus.Text == ReadingText.ReadAtLastChapter, "Next chapter at the end did not say so" );
        Execute( studio, "read-previous-chapter" );
        Assert.True( studio.State.ActivePath == spine[ ^ 2 ], "Previous chapter did not open the one before: " + studio.State.ActivePath );
        Execute( studio, "read-first", "read-previous-chapter" );
        Assert.True( studio.State.ActivePath == spine[ 0 ] && studio.GlobalStatus.Text == ReadingText.ReadAtFirstChapter, "Previous chapter at the start did not say so" );

        // A screen is one page of the reading view's scroll, which the reading position then follows. Going back shows the screen that the reader came from (#434).
        var scroll = studio.Views[ BookSide.Revision ].DesignScroll!;
        studio.UpdateLayout();
        var top = scroll.Offset.Y;
        Execute( studio, "read-next-screen" );
        studio.UpdateLayout();
        var paged = scroll.Offset.Y;
        Execute( studio, "read-previous-screen" );
        studio.UpdateLayout();
        Assert.True( paged > top && LayoutValue.Unchanged( top, scroll.Offset.Y ),
            $"Next and previous screen did not page the reading view: {top} → {paged} → {scroll.Offset.Y}" );

        // Every group fits at desktop, tablet and phone widths, and every control is named and explained.
        var faults = new List<string>();
        foreach ( var width in new[] { 1440d, 1024d, 800d, 480d } )
        {
            _ = RibbonGroupFaultsAt( studio, width, tab => tab is StudioRibbonTab.Reading or StudioRibbonTab.Annotations,
                control => control is Button or ComboBox or NumericUpDown && control.IsVisible, false, faults ).ToArray();
            foreach ( var tab in new[] { StudioRibbonTab.Reading, StudioRibbonTab.Annotations } )
            {
                studio.Ribbon.SelectedItem = RibbonTab( studio, tab );
                studio.UpdateLayout();
                SaveCapture( studio, $"reading-ribbons-{tab}-{width}.png" );
            }
        }

        Assert.True( faults.Count == 0, string.Join( "; ", faults.Distinct().Take( 8 ) ) );
        Assert.True( Preserved( studio.Session.Project.After!, revision ), "A reading ribbon command changed the book" );

        CloseFollowingBook( studio );
        return;
        StudioRibbonTab[] Shown() => ShownRibbonTabs( studio );

        ReadingPreferences? Current()
        {
            ReadingPreferences? seen = null;
            studio.DialogAnswers.Reading = ( current, _ ) =>
            {
                seen = current;
                return Task.FromResult<ReadingPreferences?>( null );
            };
            Execute( studio, "reading-settings" );
            return seen;
        }
    }
}
