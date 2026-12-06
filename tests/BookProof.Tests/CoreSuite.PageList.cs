namespace Vipl.BookProof.Tests;

internal sealed partial class CoreSuite
{
    private async Task PageListChecks()
    {
        await Test( "Page list builds from page markers in reading order, refuses duplicates, broken and non-marker targets, keeps the toc and survives reopening the saved package",
            async () =>
            {
                var book = await ContentsBook( ContentsNavigation ).ConfigureAwait( false );
                await book.ReplaceDocumentSourceAsync( "a.xhtml", "<html xmlns='http://www.w3.org/1999/xhtml' xmlns:epub='http://www.idpf.org/2007/ops'><head><title>A</title></head><body><h1>A</h1>"
                                                                  + "<span id='p1' epub:type='pagebreak' title='i'/><p id='detail'>Detail</p><span id='p2' role='doc-pagebreak' aria-label='ii'/></body></html>" ).ConfigureAwait( false );
                await book.ReplaceDocumentSourceAsync( "b.xhtml", "<html xmlns='http://www.w3.org/1999/xhtml' xmlns:epub='http://www.idpf.org/2007/ops'><head><title>B</title></head><body>"
                                                                  + "<span id='p3' epub:type='pagebreak'>1</span><h1>B</h1></body></html>" ).ConfigureAwait( false );
                var session = new EditingSession( new ReviewProject
                {
                    After = book
                } );
                var form = PageList.Read( book );
                var markers = PageList.Markers( book, form.NavigationPath );
                Check( form is { Exists: false, Entries.IsEmpty: true } && markers.SequenceEqual( [ new PageListEntry( "i", "a.xhtml#p1" ), new( "ii", "a.xhtml#p2" ), new( "1", "b.xhtml#p3" ) ] ),
                    "The markers were not proposed in reading order: " + string.Join( " ", markers ) );

                PageListEntry[] faulty = [ new( "i", "a.xhtml#p1" ),
                    new( "i", "a.xhtml#p2" ),
                    new( "x", "a.xhtml#p2" ),
                    new( "y", "a.xhtml#missing" ),
                    new( "z", "a.xhtml#detail" ),
                    new( "", "b.xhtml#p3" ) ];
                Check( PageList.Rows( book, form.NavigationPath, faulty ).All( row => row.Problem is not null ), "A faulty page-list entry had no problem" );
                Check( PageList.Rows( book, form.NavigationPath, markers ).All( row => row.Problem is null ), "Valid marker entries had problems" );

                var navigation = book.GetDocumentSource( "nav.xhtml" );
                await session.EditPageListAsync( form, markers ).ConfigureAwait( false );
                var applied = session.Project.After!.GetDocumentSource( "nav.xhtml" );
                Check( applied.Contains( "<nav epub:type=\"page-list\" hidden=\"hidden\">" ) && applied.Contains( "<li><a href=\"b.xhtml#p3\">1</a></li>" )
                    && TableOfContents.Read( session.Project.After! ).Entries.Length == 3 && applied.Contains( "epub:type=\"landmarks\"" ),
                    "The page list was not added beside the toc: " + applied );

                var reopened = await Book.LoadBytesAsync( "reopened.epub", await session.Project.After!.ExportBytesAsync().ConfigureAwait( false ) ).ConfigureAwait( false );
                Check( PageList.Read( reopened ).Entries.SequenceEqual( markers ), "The saved package lost the page list" );

                var edited = PageList.Read( session.Project.After! );
                await session.EditPageListAsync( edited, [ markers[ 2 ] ] ).ConfigureAwait( false );
                Check( PageList.Read( session.Project.After! ).Entries.SequenceEqual( [ markers[ 2 ] ] ), "Editing the existing list failed" );
                await session.UndoAsync().ConfigureAwait( false );
                await session.UndoAsync().ConfigureAwait( false );
                Check( session.Project.After!.GetDocumentSource( "nav.xhtml" ) == navigation, "Undo did not restore the navigation document" );
            } ).ConfigureAwait( false );
    }
}
