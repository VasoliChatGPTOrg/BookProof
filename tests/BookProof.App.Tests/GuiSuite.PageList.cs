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

        Test( "Book cover chooses an existing image or imports a file, keeps the shared image and its text, cancels without edits and undoes",
            () =>
        {
            var book = ContentsBook();
            book.Resources[ "shared.png" ] = [ .. Convert.FromBase64String( GuiImagePng ) ];
            var studio = OpenRevision( book );
            var package = studio.Session.Project.After!.PackagePath!;
            var original = studio.Session.Project.After!.Resources[ package ].ToArray();
            BookCoverState? offered = null;
            studio.DialogAnswers.BookCover = state =>
            {
                offered = state;
                return Task.FromResult<BookCoverChoice?>( null );
            };
            Execute( studio, "book-cover" );
            Check( offered is { Path: null } && offered.Candidates.Contains( "shared.png" ) && studio.Session.Project.After!.Resources[ package ].SequenceEqual( original ),
                "Cancelling changed the package or the image was not offered" );

            studio.DialogAnswers.BookCover = _ => Task.FromResult<BookCoverChoice?>( new( "shared.png", false ) );
            Execute( studio, "book-cover" );
            Check( BookCover.Read( studio.Session.Project.After! ).Path == "shared.png" && studio.GlobalStatus.Text == UiText.Format( UiText.BookCoverChanged, "shared.png" ),
                "The existing image did not become the cover: " + studio.GlobalStatus.Text );

            var file = Path.Combine( temp, "new-cover.png" );
            File.WriteAllBytes( file, Convert.FromBase64String( GuiImagePng ) );
            studio.Files.Pick = ( _, _ ) => Task.FromResult<string?>( file );
            studio.DialogAnswers.BookCover = _ => Task.FromResult<BookCoverChoice?>( new( null, true ) );
            Execute( studio, "book-cover" );
            Check( BookCover.Read( studio.Session.Project.After! ).Path is { } imported && imported != "shared.png" && studio.Session.Project.After!.Resources.ContainsKey( "shared.png" ),
                "The imported image did not replace the cover while keeping the shared image" );
            Execute( studio, "undo" );
            Execute( studio, "undo" );
            Check( studio.Session.Project.After!.Resources[ package ].SequenceEqual( original ), "Undo did not restore the package" );
            studio.CloseTestSession();
        } );
    }
}
