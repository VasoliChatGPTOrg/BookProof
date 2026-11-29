internal sealed partial class GuiSuite
{
    private static string NavigationSource( StudioWindow studio ) => studio.Session.Project.After!.GetDocumentSource( "nav.xhtml" );

    private void PageListChecks()
    {
        Test( "Page list offers the book's page markers, cancels without edits and applies one undoable page-list nav beside the toc",
            () =>
        {
            var studio = OpenRevision( ContentsBook() );
            var original = NavigationSource( studio );
            PageListDialogRequest? offered = null;
            studio.DialogAnswers.PageList = request =>
            {
                offered = request;
                return Task.FromResult<ImmutableArray<PageListEntry>?>( null );
            };
            Execute( studio, "page-list" );
            Check( offered is { Entries.IsEmpty: true } && offered.Markers.SequenceEqual( [ new PageListEntry( "1", "book.xhtml#page1" ), new( "2", "book.xhtml#page2" ), new( "3", "book.xhtml#page3" ) ] ) && NavigationSource( studio ) == original,
                "The page list did not offer the marker or changed the navigation on cancel: " + ( offered is null ? studio.GlobalStatus.Text : string.Join( " ", offered.Markers ) ) );

            studio.DialogAnswers.PageList = request => Task.FromResult<ImmutableArray<PageListEntry>?>( request.Markers );
            Execute( studio, "page-list" );
            Check( NavigationSource( studio ).Contains( "<li><a href=\"book.xhtml#page3\">3</a></li>" ) && NavigationSource( studio ).Contains( "epub:type='toc'" )
                && studio.GlobalStatus.Text == UiText.Format( UiText.PageListChanged, 3 ),
                "The page list was not applied: " + studio.GlobalStatus.Text );
            Execute( studio, "undo" );
            Check( NavigationSource( studio ) == original, "Undo did not remove the page list" );
            studio.CloseTestSession();
        } );
    }
}
