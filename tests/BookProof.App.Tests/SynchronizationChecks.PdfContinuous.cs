

namespace Vipl.BookProof.App.Tests;

public sealed partial class SynchronizationChecks
{
    [ AvaloniaFact( DisplayName = "The continuous PDF view stacks sized pages, renders them near the viewport and leads locked synchronization by the page in view" ) ]
    public void ContinuousPdfViewStacksSizedPages()
    {
        var studio = StartupDemo();
        Execute( studio, "three-way", "sync-pdf-revision", "sync-locked", "pdf-previous" );
        Pump( studio.WhenIdleAsync() );
        var first = studio.State.ViewFor( BookSide.Revision, "book.xhtml" ).Position;
        Execute( studio, "pdf-continuous" );
        studio.UpdateLayout();
        var column = studio.EditorHost.GetVisualDescendants().OfType<StackPanel>().Single( panel => panel.Classes.Contains( "studio-pdf-continuous" ) );
        var pages = column.GetVisualDescendants().OfType<Image>().ToArray();
        Assert.True( studio.State.PdfView.Continuous && pages.Length == studio.PdfPages.Scan.PageCount && pages.All( page => page is { Height: > 0, Width: > 0 } )
            && !studio.EditorHost.GetVisualDescendants().OfType<Control>().Any( control => control.Classes.Contains( "studio-pdf-image" ) ),
            "The continuous view did not replace the single page with one sized slot per page" );
        WaitForUi( () => pages[ 0 ].Source is not null );

        var scroll = column.GetVisualAncestors().OfType<ScrollViewer>().First();
        WheelOver( studio, scroll );
        scroll.Offset = new( 0, pages[ 2 ].TranslatePoint( default, column )!.Value.Y );
        Dispatcher.UIThread.RunJobs();
        Pump( studio.WhenIdleAsync() );
        var followed = studio.State.ViewFor( BookSide.Revision, "book.xhtml" ).Position;
        Assert.True( studio.Session.Project.PdfPage == 3 && followed is not null && followed != first,
            $"Scrolling to the third page did not show it and lead the Revision: page {studio.Session.Project.PdfPage}, {first} → {followed} · {studio.GlobalStatus.Text}" );
        WaitForUi( () => pages[ 2 ].Source is not null );

        Execute( studio, "pdf-previous" );
        studio.UpdateLayout();
        var secondTop = Math.Min( ( ( Control ) pages[ 1 ].Parent! ).Bounds.Y, scroll.Extent.Height - scroll.Viewport.Height );
        Assert.True( studio.Session.Project.PdfPage == 2 && studio.State.PdfView.Page == 2 && Math.Abs( scroll.Offset.Y - secondTop ) < 1,
            $"Page navigation did not move the continuous column to the shown page: offset {scroll.Offset.Y}, expected {secondTop}, extent {scroll.Extent.Height}, viewport {scroll.Viewport.Height}, page {studio.Session.Project.PdfPage}/{studio.State.PdfView.Page}" );
        Assert.True( studio.SearchCommandsFor( "reference rectangle" ).Single( match => match.Id == "pdf-reference-region" ).DisabledReason == PdfEvidenceText.PdfRegionNeedsSinglePage,
            "Reference rectangles were offered without the single page they are drawn on" );

        // #740: the window's own move is no page change by the reader, and the reader who comes back to the place where it ended is one.
        var placed = scroll.Offset;
        foreach ( var ( offset, page ) in new[]
        {
            ( new( 0, 0 ), 1 ), ( placed, 2 )
        } )
        {
            WheelOver( studio, scroll );
            scroll.Offset = offset;
            Dispatcher.UIThread.RunJobs();
            Pump( studio.WhenIdleAsync() );
            Assert.Equal( page, studio.Session.Project.PdfPage );
        }

        Execute( studio, "pdf-continuous" );
        studio.UpdateLayout();
        Assert.True( !studio.State.PdfView.Continuous && studio.Session.Project.PdfPage == 2
            && studio.EditorHost.GetVisualDescendants().OfType<Control>().Any( control => control.Classes.Contains( "studio-pdf-image" ) ),
            "Leaving the continuous view did not return to the single shown page" );
    }
}
