namespace Vipl.BookProof.App.Tests;

internal sealed partial class GuiSuite
{
    private void PdfContinuousChecks()
    {
        Test( "The continuous PDF view stacks sized pages, renders them near the viewport and leads locked synchronization by the page in view",
            () =>
        {
            var studio = StartupDemo();
            Execute( studio, "three-way", "sync-pdf-revision", "sync-locked", "pdf-previous" );
            Pump( () => studio.SynchronizationTask );
            var first = studio.State.ViewFor( BookSide.Revision, "book.xhtml" ).Position;
            Execute( studio, "pdf-continuous" );
            studio.UpdateLayout();
            var column = studio.EditorHost.GetVisualDescendants().OfType<StackPanel>().Single( panel => panel.Classes.Contains( "studio-pdf-continuous" ) );
            var pages = column.GetVisualDescendants().OfType<Image>().ToArray();
            Check( studio.State.PdfView.Continuous && pages.Length == studio.LivePdfCount && pages.All( page => page.Height > 0 && page.Width > 0 )
                && !studio.EditorHost.GetVisualDescendants().OfType<Control>().Any( control => control.Classes.Contains( "studio-pdf-image" ) ),
                "The continuous view did not replace the single page with one sized slot per page" );
            WaitForUi( () => pages[ 0 ].Source is not null );

            var scroll = column.GetVisualAncestors().OfType<ScrollViewer>().First();
            WheelOver( studio, scroll );
            scroll.Offset = new( 0, pages[ 2 ].TranslatePoint( default, column )!.Value.Y );
            Dispatcher.UIThread.RunJobs();
            Pump( () => studio.SynchronizationTask );
            var followed = studio.State.ViewFor( BookSide.Revision, "book.xhtml" ).Position;
            Check( studio.Session.Project.PdfPage == 3 && followed is not null && followed != first,
                $"Scrolling to the third page did not show it and lead the Revision: page {studio.Session.Project.PdfPage}, {first} → {followed} · {studio.GlobalStatus.Text}" );
            WaitForUi( () => pages[ 2 ].Source is not null );

            Execute( studio, "pdf-previous" );
            studio.UpdateLayout();
            var secondTop = Math.Min( ( ( Control ) pages[ 1 ].Parent! ).Bounds.Y, scroll.Extent.Height - scroll.Viewport.Height );
            Check( studio.Session.Project.PdfPage == 2 && studio.State.PdfView.Page == 2 && Math.Abs( scroll.Offset.Y - secondTop ) < 1,
                $"Page navigation did not move the continuous column to the shown page: offset {scroll.Offset.Y}, expected {secondTop}, extent {scroll.Extent.Height}, viewport {scroll.Viewport.Height}, page {studio.Session.Project.PdfPage}/{studio.State.PdfView.Page}" );
            Check( studio.SearchCommandsFor( "reference rectangle" ).Single( match => match.Id == "pdf-reference-region" ).DisabledReason == UiText.PdfRegionNeedsSinglePage,
                "Reference rectangles were offered without the single page they are drawn on" );

            Execute( studio, "pdf-continuous" );
            studio.UpdateLayout();
            Check( !studio.State.PdfView.Continuous && studio.Session.Project.PdfPage == 2
                && studio.EditorHost.GetVisualDescendants().OfType<Control>().Any( control => control.Classes.Contains( "studio-pdf-image" ) ),
                "Leaving the continuous view did not return to the single shown page" );
            studio.CloseTestSession();
        } );
    }
}
