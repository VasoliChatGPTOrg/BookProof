using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Vipl.BookProof.PrintModel;
using Vipl.BookProof.PrintSetup.Localization;
using Vipl.BookProof.UI.Localization;
using Xunit;

namespace Vipl.BookProof.PrintSetup.Tests;

/// <summary>Issue #688 (output fidelity), stage "before and after" transferred from #591: where the print preview shows that two prints differ.</summary>
public sealed class PrintComparisonTests
{
    private static readonly IBrush DeleteInk = Brushes.Maroon, DeleteGround = Brushes.MistyRose, InsertInk = Brushes.DarkGreen, InsertGround = Brushes.Honeydew;

    // #688, "cover changed-page visualization". #591 left this open: "Changed pages are reported only in the status line, not
    // marked on the pages." Every page or sheet side that differs is framed in both prints and among the thumbnails, in the
    // colors of the text comparison, which the captions over the prints have too, and its accessible name says so. What is
    // the same, and a place the other print has no page for, stays unmarked, and nothing is marked while the preview does
    // not compare.
    [ AvaloniaFact( DisplayName = "The comparison frames exactly the pages and sheet sides that differ, in both prints and among the thumbnails, and their names say so" ) ]
    public void MarksWhatDiffers()
    {
        RibbonMenu.LoadStyles( true );
        var resources = Application.Current!.Resources;
        ( resources[ "Studio.Diff.DeleteText" ], resources[ "Studio.Diff.DeleteBackground" ] ) = ( DeleteInk, DeleteGround );
        ( resources[ "Studio.Diff.InsertText" ], resources[ "Studio.Diff.InsertBackground" ] ) = ( InsertInk, InsertGround );
        using PrintPreviewPanel panel = new( new() );
        Window window = new()
        {
            Width = 1200,
            Height = 1200,
            Content = panel
        };
        window.Show();

        // The second page was revised and the last one is new. With two pages on a side, the first and the third side
        // differ, and the back of the second sheet is blank in both prints.
        var before = Print( "Title", "One", "Two", "Three", "Four" );
        var after = Print( "Title", "One, revised", "Two", "Three", "Four", "Five" );
        var profile = PrintProfiles.Create( PrintProfiles.NewId(), "Proof copy" );
        panel.Show( after, profile, new( before, profile, PrintComparisonBasis.Original, "Before", PrintComparison.Create( before.PageTexts, after.PageTexts ) ) );
        Arrange( view => view with
        {
            Arrangement = PrintPreviewArrangement.Multiple
        } );
        Assert.Empty( panel.ShownBeforeUnits );
        Assert.Empty( Framed( panel ) );
        Assert.Equal( Enumerable.Range( 1, 6 ).Select( Page ), Thumbnails().Select( AutomationProperties.GetName ) );
        Assert.All( Thumbnails(), row => Assert.Null( Frame( row ).BorderBrush ) );

        Arrange( view => view with
        {
            Compare = true
        } );
        Assert.Equal( [ ( true, 1 ), ( false, 1 ), ( false, 5 ) ], Framed( panel ) );
        Assert.Equal( [ ( "Before", DeleteInk, DeleteGround ), ( PrintSetupText.PrintCompareAfter, InsertInk, InsertGround ) ],
            panel.Captions.Select( caption => panel.GetVisualDescendants().OfType<TextBlock>().Single( text => text.Text == caption ) )
                .Select( text => ( text.Text, text.Foreground, text.Background ) ) );
        string[] names = [ Page( 1 ), Differs( Page( 2 ) ), Page( 3 ), Page( 4 ), Page( 5 ), Differs( Page( 6 ) ) ];
        Assert.Equal( names, panel.ShownUnits.Select( AutomationProperties.GetName ) );
        Assert.Equal( names, Thumbnails().Select( AutomationProperties.GetName ) );
        Assert.Equal( names, Thumbnails().Select( ToolTip.GetTip ) );
        Assert.Equal( [ null, InsertInk, null, null, null, InsertInk ], Thumbnails().Select( row => Frame( row ).BorderBrush ) );
        Assert.Equal( [ Of( 1, 5 ),
            Differs( Of( 2, 5 ) ),
            Of( 3, 5 ),
            Of( 4, 5 ),
            Of( 5, 5 ),
            PrintSetupText.PrintCompareNoUnit ],
            panel.ShownBeforeUnits.Select( unit => AutomationProperties.GetName( unit )![ ControlsText.Format( PrintSetupText.PrintCompareBeforeUnit, "" ).Length .. ] ) );

        Arrange( view => view with
        {
            Surface = PrintPreviewSurface.Sheets
        } );
        Assert.Equal( [ ( true, 0 ), ( false, 0 ), ( false, 2 ) ], Framed( panel ) );
        Assert.Equal( [ InsertInk, null, InsertInk, null ], Thumbnails().Select( row => Frame( row ).BorderBrush ) );

        Arrange( view => view with
        {
            Compare = false
        } );
        Assert.Empty( Framed( panel ) );
        Assert.All( Thumbnails(), row => Assert.Null( Frame( row ).BorderBrush ) );
        window.Close();
        return;

        void Arrange( Func<PrintPreviewView, PrintPreviewView> change )
        {
            panel.Change( ( view, _ ) => change( view ) );
            Dispatcher.UIThread.RunJobs();
        }

        ListBoxItem[] Thumbnails() => [ .. panel.GetVisualDescendants().OfType<ListBoxItem>() ];

        static Border Frame( ListBoxItem thumbnail ) => Assert.Single( thumbnail.GetVisualDescendants().OfType<Border>(), border => border.Child is StackPanel );

        static string Page( int number ) => Of( number, 6 );

        static string Of( int number, int count ) => ControlsText.Format( PrintSetupText.PrintPreviewPageOf, number, count );

        static string Differs( string place ) => ControlsText.Format( PrintSetupText.PrintCompareUnitDiffers, place );
    }

    /// <summary>
    /// The framed units of both prints, those of the print compared with first. A frame has to cover the whole unit, in the
    /// ink and the ground of its print, and exactly the units that differ have one.
    /// </summary>
    private static List<( bool Before, int Unit )> Framed( PrintPreviewPanel panel )
    {
        List<( bool, int )> framed = [];
        foreach ( var unit in panel.ShownBeforeUnits.Concat( panel.ShownUnits ) )
        {
            var frame = unit.Children.OfType<Border>().SingleOrDefault();
            Assert.Equal( unit.Differs, frame is not null );
            if ( frame is null )
                continue;
            var before = panel.ShownBeforeUnits.Contains( unit );
            Assert.Same( before ? DeleteInk : InsertInk, frame.BorderBrush );
            Assert.Same( before ? DeleteGround : InsertGround, Assert.IsType<Border>( frame.Child ).BorderBrush );
            Assert.Equal( unit.Bounds.Size, frame.Bounds.Size );
            framed.Add( ( before, unit.Unit ) );
        }

        return framed;
    }

    /// <summary>A print of A5 pages with the stated texts, and of its sheets with two pages on a side.</summary>
    private static PrintArtifacts Print( params string[] pages )
    {
        const double width = 420, height = 595;
        PrintImpositionSettings settings = new( PrintImpositionKind.TwoUp, 0, PrintSheetDuplex.LongEdge, 297_000, 210_000, 0, 0, 0, false );
        return new( [ 1 ], [ 2 ], pages.Length, width, height, PrintImpositionPlan.Create( pages.Length, 148_000, 210_000, settings ), [], [ .. pages ] );
    }
}
