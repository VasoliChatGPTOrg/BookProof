using Vipl.BookProof.Core.Localization;

namespace Vipl.BookProof.Tests;

internal sealed partial class CoreSuite
{
    private const string ContentsNavigation = """
        <html xmlns="http://www.w3.org/1999/xhtml" xmlns:epub="http://www.idpf.org/2007/ops"><head><title>Contents</title></head><body>
        <nav epub:type="toc" id="toc"><h1>Contents</h1>
          <ol class="toc-list">
            <li class="part"><a href="a.xhtml" class="chapter-link">First <em>chapter</em></a>
              <ol>
                <li><a href="a.xhtml#detail">Detail</a></li>
              </ol>
            </li>
            <li><a href="b.xhtml">Second chapter</a></li>
          </ol>
        </nav>
        <nav epub:type="landmarks"><ol><li><a epub:type="bodymatter" href="a.xhtml">Start</a></li></ol></nav>
        </body></html>
        """;

    /// <summary>A two-chapter EPUB with a document outside the spine and the given navigation document.</summary>
    private static Task<Book> ContentsBook( string navigation ) => EpubBook( "contents.epub",
        "package.opf",
        new Dictionary<string, string>
        {
            [ "package.opf" ] = "<package xmlns='http://www.idpf.org/2007/opf' version='3.0'><metadata/><manifest><item id='a' href='a.xhtml' media-type='application/xhtml+xml'/><item id='b' href='b.xhtml' media-type='application/xhtml+xml'/><item id='extra' href='extra.xhtml' media-type='application/xhtml+xml'/><item id='nav' href='nav.xhtml' media-type='application/xhtml+xml' properties='nav'/></manifest><spine><itemref idref='a'/><itemref idref='b'/></spine></package>",
            [ "a.xhtml" ] = "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>A</title></head><body><h1>A</h1><p id='detail'>Detail</p></body></html>",
            [ "b.xhtml" ] = "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>B</title></head><body><h1>B</h1><h2 id='section'>Section</h2></body></html>",
            [ "extra.xhtml" ] = "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Extra</title></head><body><p>Extra</p></body></html>",
            [ "nav.xhtml" ] = navigation
        } );

    private async Task ReadingContents()
    {
        // Issue #365: Contents navigation is distinct from Resources; this protects following the table of contents
        // into the book and the fallback to spine headings with stable anchors.
        await Test( "Reading contents follow the table of contents into the book and fall back to spine headings with stable anchors",
            async () =>
            {
                var listed = BookContents.Read( await ContentsBook( ContentsNavigation ).ConfigureAwait( false ) );
                Check( Lists( listed, ( "First chapter", "a.xhtml", null, 0 ), ( "Detail", "a.xhtml", "detail", 1 ), ( "Second chapter", "b.xhtml", null, 0 ) ),
                    "The table of contents was not read as reading contents: " + string.Join( "; ", listed ) );

                // Without a table of contents the spine documents speak through their headings; other resources are not contents.
                const string landmarksOnly = "<html xmlns='http://www.w3.org/1999/xhtml' xmlns:epub='http://www.idpf.org/2007/ops'><head><title>N</title></head><body><nav epub:type='landmarks'><ol><li><a href='a.xhtml'>Start</a></li></ol></nav></body></html>";
                var book = await ContentsBook( landmarksOnly ).ConfigureAwait( false );
                var headings = BookContents.Read( book );
                Check( Lists( headings, ( "A", "a.xhtml", null, 0 ), ( "B", "b.xhtml", null, 0 ), ( "Section", "b.xhtml", "section", 1 ) ) && headings.All( entry => entry.SourceOffset is not null ) && headings.All( entry => entry.Path != "extra.xhtml" ),
                    "Spine headings were not read as reading contents: " + string.Join( "; ", headings ) );

                // Equal heading names stay apart by their position, and a draft preview replaces the committed document.
                const string draft = "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>A</title></head><body><h1>Same</h1><p>One</p><h1>Same</h1><p>no heading text follows</p><h2> </h2></body></html>";
                var drafted = BookContents.Read( book, path => path == "a.xhtml" ? draft : book.GetDocumentSource( path ) );
                var same = drafted.Where( entry => entry.Path == "a.xhtml" ).ToArray();
                Check( same.Length == 2 && same.All( entry => entry.Label == "Same" ) && same[ 0 ].SourceOffset < same[ 1 ].SourceOffset, "Equal headings of a draft were merged or an empty heading was listed" );

                const string plain = "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>A</title></head><body><p>Text only</p></body></html>";
                var unnamed = BookContents.Read( book, path => path == "a.xhtml" ? plain : book.GetDocumentSource( path ) );
                Check( unnamed[ 0 ] is { Label: "a.xhtml", Path: "a.xhtml", ElementId: null, Depth: 0, SourceOffset: null }, "A document without headings is not listed by its file name" );
                return;

                static bool Lists( IEnumerable<ContentsEntry> entries, params ( string Label, string Path, string? ElementId, int Depth )[] expected ) =>
                    entries.Select( entry => ( entry.Label, entry.Path, entry.ElementId, entry.Depth ) ).SequenceEqual( expected );
            } ).ConfigureAwait( false );
    }

    private async Task NotesOfABook()
    {
        await Test( "The notes of a book list every reference with its note across documents, name missing notes and unidentified references, and add unreferenced notes",
            async () =>
            {
                var book = await ContentsBook( ContentsNavigation ).ConfigureAwait( false );
                const string open = "<html xmlns='http://www.w3.org/1999/xhtml' xmlns:epub='http://www.idpf.org/2007/ops'><head><title>N</title></head><body>";
                await book.ReplaceDocumentSourceAsync( "a.xhtml", open + "<p>One<a id='r1' epub:type='noteref' href='#n1'>1</a> lost<a id='r2' epub:type='noteref' href='#gone'>2</a> far<a id='r3' role='doc-noteref' href='b.xhtml#e1'>3</a> bare<a epub:type='noteref' href='#n1'>4</a></p>"
                                                                       + "<aside id='n1' epub:type='footnote'><p>First   note\n text</p></aside><aside id='alone' epub:type='footnote'><p>Nobody refers here</p></aside></body></html>" ).ConfigureAwait( false );
                await book.ReplaceDocumentSourceAsync( "b.xhtml", open + "<section epub:type='endnotes'><ol><li id='e1' epub:type='endnote'><p>" + new string( 'x', 200 ) + "</p></li></ol></section></body></html>" ).ConfigureAwait( false );
                var notes = BookNotes.Read( book );
                Check( notes.Select( note => ( note.Kind, note.Label, note.ReferenceId, note.NotePath, note.NoteId, note.Problem ) ).SequenceEqual( new[]
                    {
                        ( NoteKind.Footnote, "1", "r1", "a.xhtml", "n1", NoteProblem.None ),
                        ( NoteKind.Unknown, "2", "r2", ( string? ) null, ( string? ) null, NoteProblem.MissingNote ),
                        ( NoteKind.Endnote, "3", "r3", "b.xhtml", "e1", NoteProblem.None ),
                        ( NoteKind.Footnote, "4", ( string? ) null, "a.xhtml", "n1", NoteProblem.UnidentifiedReference ),
                        ( NoteKind.Footnote, "", null, "a.xhtml", "alone", NoteProblem.Unreferenced )
                    } ),
                    "Notes: " + string.Join( "; ", notes ) );
                Check( notes[ 0 ].Text == "First note text" && notes[ 0 ].ReferencePath == "a.xhtml" && notes[ 2 ].Text.Length == 141 && notes[ 2 ].Text.EndsWith( '…' ) && notes[ 4 ].ReferencePath is null,
                    "Note excerpts or positions are wrong" );
            } ).ConfigureAwait( false );
    }

    private async Task TableOfContentsEditing()
    {
        await Test( "The table of contents reads hierarchy, targets and spine order, rewrites only the toc list with original attributes and markup, refuses new broken entries and undoes as one step",
            async () =>
            {
                var book = await ContentsBook( ContentsNavigation ).ConfigureAwait( false );
                var session = new EditingSession( new ReviewProject
                {
                    After = book
                } );
                var form = TableOfContents.Read( book );
                var rows = TableOfContents.Rows( book, form, form.Entries );
                Check( form.NavigationPath == "nav.xhtml" && form.Entries.Select( entry => ( entry.Label, entry.Href, entry.Depth ) )
                                                              .SequenceEqual( new[]
                                                              {
                                                                  ( "First chapter", "a.xhtml", 0 ), ( "Detail", "a.xhtml#detail", 1 ), ( "Second chapter", "b.xhtml", 0 )
                                                              } )
                                                          && rows.Select( row => row.SpineIndex ).SequenceEqual( new int?[] { 1, 1, 2 } ) && rows.All( row => row.Problem is null && !row.BeforePreviousInSpine ),
                    "The table of contents was not read with its hierarchy, targets and spine order" );

                var reordered = TableOfContents.Rows( book, form, [ form.Entries[ 2 ], form.Entries[ 0 ] ] );
                Check( !reordered[ 0 ].BeforePreviousInSpine && reordered[ 1 ].BeforePreviousInSpine && reordered.All( row => !row.Blocking ), "An entry before the previous one in reading order was not marked" );

                foreach ( var ( entries, problem ) in new ( TocEntry[], string )[]
                         {
                             ( [ .. form.Entries, new( "Missing", "missing.xhtml", 0 ) ], ErrorText.Format( ErrorText.ReferenceTargetIsNotAResourceInThisLoaded, "missing.xhtml" ) ),
                             ( [ .. form.Entries, new( "Fragment", "b.xhtml#nowhere", 0 ) ], ErrorText.Format( ErrorText.TableOfContentsFragmentIsMissing, "nowhere", "b.xhtml" ) ),
                             ( [ .. form.Entries, new( "Extra", "extra.xhtml", 0 ) ], ErrorText.Format( ErrorText.TableOfContentsTargetIsNotInTheSpine, "extra.xhtml" ) ),
                             ( [ .. form.Entries, new( "Remote", "https://example.com/", 0 ) ], ErrorText.OnlyReferencesToResourcesInThisLoadedBookCan ),
                             ( [ .. form.Entries, new( " ", "b.xhtml", 0 ) ], ErrorText.EnterATableOfContentsLabel ),
                             ( [ .. form.Entries, new( "Deep", "b.xhtml#section", 2 ) ], ErrorText.TableOfContentsEntrySkipsALevel )
                         } )
                {
                    var version = session.ChangeVersion;
                    string? refusal = null;
                    try
                    {
                        await session.EditTableOfContentsAsync( form with
                        {
                            Entries = [ .. entries ]
                        } ).ConfigureAwait( false );
                    }
                    catch ( InvalidDataException error )
                    {
                        refusal = error.Message;
                    }

                    Check( refusal?.EndsWith( problem, StringComparison.Ordinal ) == true && session.ChangeVersion == version && session.Project.After!.GetDocumentSource( "nav.xhtml" ) == form.Source,
                        $"Expected the refusal '{problem}' but got '{refusal}'" );
                }

                await session.EditTableOfContentsAsync( form with
                {
                    Entries = [ form.Entries[ 0 ], form.Entries[ 1 ], form.Entries[ 2 ] with
                    {
                        Label = "Chapter two"
                    }, new( "Section", "b.xhtml#section", 1 ) ]
                } ).ConfigureAwait( false );
                var written = session.Project.After!.GetDocumentSource( "nav.xhtml" );
                var reread = TableOfContents.Read( session.Project.After! );
                Check( reread.Entries.Select( entry => ( entry.Label, entry.Href, entry.Depth ) )
                           .SequenceEqual( new[]
                           {
                               ( "First chapter", "a.xhtml", 0 ), ( "Detail", "a.xhtml#detail", 1 ), ( "Chapter two", "b.xhtml", 0 ), ( "Section", "b.xhtml#section", 1 )
                           } )
                       && written.Contains( "<li class=\"part\"><a class=\"chapter-link\" href=\"a.xhtml\">First <em>chapter</em></a>", StringComparison.Ordinal )
                       && written.Contains( "<nav epub:type=\"toc\" id=\"toc\"><h1>Contents</h1>", StringComparison.Ordinal ) && written.Contains( "<ol class=\"toc-list\">", StringComparison.Ordinal )
                       && written.Contains( "<nav epub:type=\"landmarks\"><ol><li><a epub:type=\"bodymatter\" href=\"a.xhtml\">Start</a></li></ol></nav>", StringComparison.Ordinal ) && session.Dirty,
                    "The toc list was not rewritten with the original attributes, markup and other navs: " + written );

                await session.EditTableOfContentsAsync( reread with
                {
                    Entries = [ reread.Entries[ 0 ], reread.Entries[ 1 ], reread.Entries[ 2 ] ]
                } ).ConfigureAwait( false );
                Check( TableOfContents.Read( session.Project.After! ).Entries.Length == 3, "An entry was not removed" );
                await session.UndoAsync().ConfigureAwait( false );
                await session.UndoAsync().ConfigureAwait( false );
                Check( session.Project.After!.GetDocumentSource( "nav.xhtml" ) == form.Source, "Undo did not restore the navigation document" );

                var stale = form with
                {
                    Source = form.Source + " "
                };
                var staleRefusal = "";
                try
                {
                    await session.EditTableOfContentsAsync( stale ).ConfigureAwait( false );
                }
                catch ( InvalidOperationException error )
                {
                    staleRefusal = error.Message;
                }

                Check( staleRefusal == ErrorText.TheTableOfContentsChangedBeforeItWasApplied, "A table of contents read from another source was applied" );
            } ).ConfigureAwait( false );

        await Test( "A table of contents keeps problems it already had out of the way of unrelated changes",
            async () =>
            {
                var book = await ContentsBook( ContentsNavigation.Replace( "b.xhtml\">Second chapter", "missing.xhtml\">Second chapter", StringComparison.Ordinal ) ).ConfigureAwait( false );
                var session = new EditingSession( new ReviewProject
                {
                    After = book
                } );
                var form = TableOfContents.Read( book );
                var rows = TableOfContents.Rows( book, form, form.Entries );
                Check( rows[ 2 ].Problem is not null && !rows[ 2 ].Blocking, "An existing broken entry blocked the table" );
                await session.EditTableOfContentsAsync( form with
                {
                    Entries = [ form.Entries[ 0 ] with
                    {
                        Label = "Renamed"
                    }, form.Entries[ 1 ], form.Entries[ 2 ] ]
                } ).ConfigureAwait( false );
                Check( TableOfContents.Read( session.Project.After! ).Entries[ 0 ].Label == "Renamed", "An unrelated change was blocked by an existing problem" );
            } ).ConfigureAwait( false );

        // Issue #436: the reading contents filter with ancestors, show the path to an entry, mark missing targets and
        // keep a back and forward history; this protects those behaviours and the bound on the history.
        await Test( "Contents navigation filters with ancestors, names the path to an entry, finds the entry being read, marks missing targets and keeps a bounded back and forward history",
            async () =>
            {
                var book = await ContentsBook( ContentsNavigation ).ConfigureAwait( false );
                var entries = BookContents.Read( book );
                Check( BookContents.Listed( book ), "A book with a table of contents is not reported as listed" );
                Check( Vipl.BookProof.Core.ContentsNavigation.Filter( entries, " " ).SequenceEqual( [ 0, 1, 2 ] ), "An empty filter hides entries" );
                Check( Vipl.BookProof.Core.ContentsNavigation.Filter( entries, " DETAIL " ).SequenceEqual( [ 0, 1 ] ), "A match is shown without the entry it stands under" );
                Check( Vipl.BookProof.Core.ContentsNavigation.Filter( entries, "second" ).SequenceEqual( [ 2 ] ) && Vipl.BookProof.Core.ContentsNavigation.Filter( entries, "absent" ).IsEmpty, "The filter does not keep exactly the matching entries" );
                Check( Vipl.BookProof.Core.ContentsNavigation.Breadcrumb( entries, 1 ).SequenceEqual( [ 0, 1 ] ) && Vipl.BookProof.Core.ContentsNavigation.Breadcrumb( entries, 2 ).SequenceEqual( [ 2 ] )
                    && Vipl.BookProof.Core.ContentsNavigation.Breadcrumb( entries, - 1 ).IsEmpty && Vipl.BookProof.Core.ContentsNavigation.Breadcrumb( entries, 3 ).IsEmpty,
                    "The path to an entry is wrong" );
                Check( Vipl.BookProof.Core.ContentsNavigation.Find( entries, "a.xhtml", "detail", null ) == 1 && Vipl.BookProof.Core.ContentsNavigation.Find( entries, "a.xhtml", "other", null ) == - 1,
                    "An entry is not found by its exact place" );
                Check( Vipl.BookProof.Core.ContentsNavigation.MissingAnchors( entries, book.GetDocumentSource ).IsEmpty, "An existing target is reported missing" );

                var broken = await ContentsBook( ContentsNavigation.Replace( "a.xhtml#detail", "a.xhtml#gone", StringComparison.Ordinal ) ).ConfigureAwait( false );
                Check( Vipl.BookProof.Core.ContentsNavigation.MissingAnchors( BookContents.Read( broken ), broken.GetDocumentSource ).SequenceEqual( [ 1 ] ), "A missing target element is not reported" );

                // Without a table of contents the place inside a document selects the heading it stands under.
                const string landmarksOnly = "<html xmlns='http://www.w3.org/1999/xhtml' xmlns:epub='http://www.idpf.org/2007/ops'><head><title>N</title></head><body><nav epub:type='landmarks'><ol><li><a href='a.xhtml'>Start</a></li></ol></nav></body></html>";
                var unlisted = await ContentsBook( landmarksOnly ).ConfigureAwait( false );
                var headings = BookContents.Read( unlisted );
                Check( !BookContents.Listed( unlisted ), "Headings are reported as a table of contents" );
                Check( Vipl.BookProof.Core.ContentsNavigation.Current( headings, "b.xhtml", null ) == 1 && Vipl.BookProof.Core.ContentsNavigation.Current( headings, "b.xhtml", headings[ 2 ].SourceOffset ) == 2
                    && Vipl.BookProof.Core.ContentsNavigation.Current( headings, "b.xhtml", headings[ 2 ].SourceOffset - 1 ) == 1 && Vipl.BookProof.Core.ContentsNavigation.Current( headings, "extra.xhtml", 0 ) == - 1,
                    "The entry being read is not the last heading at or before the place" );

                var history = new NavigationHistory<string>();
                Check( history is { CanGoBack: false, CanGoForward: false } && history.Back() is null && history.Forward() is null, "An empty history moves" );
                history.Visit( "a" );
                history.Visit( "b" );
                history.Visit( "b" );
                history.Visit( "c" );
                Check( history.Count == 3 && history.Back() == "b" && history.Back() == "a" && !history.CanGoBack && history.Forward() == "b", "Back and Forward do not walk the visited places" );
                history.Visit( "d" );
                Check( history is { Count: 3, CanGoForward: false, Current: "d" } && history.Back() == "b", "A new place did not drop the places ahead of it" );
                for ( var place = 0; place < NavigationHistory<string>.Capacity + 5; place ++ )
                {
                    history.Visit( "p" + place );
                }
                Check( history.Count == NavigationHistory<string>.Capacity && history.Current == "p" + ( NavigationHistory<string>.Capacity + 4 ), "The history is not bounded" );
                history.Clear();
                Check( history is { Count: 0, Current: null, CanGoBack: false }, "Clear left places" );
            } ).ConfigureAwait( false );

        // Issue #435: source pages come from the EPUB page list and the page markers in reading order with the book's
        // own labels; this protects Roman and repeated labels, entries that lead nowhere and locating a reading place.
        await Test( "Source pages come from the page list and the page markers in reading order, keep Roman and repeated labels, count entries that lead nowhere and locate a reading place",
            async () =>
            {
                const string navigation = """
                                          <html xmlns="http://www.w3.org/1999/xhtml" xmlns:epub="http://www.idpf.org/2007/ops"><head><title>Contents</title></head><body>
                                          <nav epub:type="toc" id="toc"><ol><li><a href="a.xhtml">First</a></li></ol></nav>
                                          <nav epub:type="page-list"><ol>
                                            <li><a href="b.xhtml#section">12</a></li>
                                            <li><a href="a.xhtml#detail">xii</a></li>
                                            <li><a href="a.xhtml#gone">13</a></li>
                                            <li><a href="extra.xhtml#x">14</a></li>
                                          </ol></nav>
                                          </body></html>
                                          """;
                var book = await ContentsBook( navigation ).ConfigureAwait( false );
                var set = SourcePages.Read( book );
                Check( set is { Origin: SourcePageOrigin.PageList, Unresolved: 2 }
                       && set.Pages.Select( page => ( page.Label, page.Path, page.ElementId, page.Document ) ).SequenceEqual( [ ( "xii", "a.xhtml", "detail", 0 ), ( "12", "b.xhtml", "section", 1 ) ] ),
                    "The page list was not read in reading order: " + string.Join( "; ", set.Pages ) + " unresolved " + set.Unresolved );

                // Markers the list does not name are pages too, with their own labels; a marker inside a paragraph keeps its exact place.
                const string marked = "<html xmlns='http://www.w3.org/1999/xhtml' xmlns:epub='http://www.idpf.org/2007/ops'><head><title>A</title></head><body><h1>A</h1>"
                                      + "<p id='detail'>Detail <span epub:type='pagebreak' role='doc-pagebreak' id='p13' aria-label='xii'></span>continues <span role='doc-pagebreak' title='15'></span>here</p></body></html>";
                var drafted = SourcePages.Read( book, path => path == "a.xhtml" ? marked : book.GetDocumentSource( path ) );
                Check( drafted.Pages.Select( page => page.Label ).SequenceEqual( [ "xii", "xii", "15", "12" ] ) && drafted.Pages[ 1 ].Offset == marked.IndexOf( "<span epub", StringComparison.Ordinal )
                    && drafted.Pages[ 2 ].ElementId is null && drafted.Pages[ 1 ].Offset < drafted.Pages[ 2 ].Offset,
                    "Markers of a draft were not read with repeated and nonconsecutive labels: " + string.Join( "; ", drafted.Pages ) );
                Check( SourcePages.Find( drafted.Pages, " XII " ).SequenceEqual( [ 0, 1 ] ) && SourcePages.Find( drafted.Pages, "13" ).IsEmpty && SourcePages.Find( drafted.Pages, " " ).IsEmpty,
                    "Pages are not found by their own labels" );

                var pages = drafted.Pages;
                Check( SourcePages.Current( pages, 0, 0 ) == - 1 && SourcePages.Current( pages, 0, pages[ 1 ].Offset ) == 1 && SourcePages.Current( pages, 0, pages[ 2 ].Offset - 1 ) == 1
                       && SourcePages.Current( pages, 1, 0 ) == 2 && SourcePages.Current( pages, 2, 0 ) == 3,
                    "The page of a reading place is wrong" );
                Check( SourcePages.Neighbour( pages, 0, pages[ 1 ].Offset, true ) == 2 && SourcePages.Neighbour( pages, 0, pages[ 1 ].Offset, false ) == 0
                    && SourcePages.Neighbour( pages, 0, pages[ 0 ].Offset, false ) == - 1 && SourcePages.Neighbour( pages, 1, pages[ 3 ].Offset, true ) == - 1 && SourcePages.Neighbour( pages, - 1, - 1, true ) == 0,
                    "The next or previous page is wrong" );

                // A book with neither a page list nor markers has no source pages; none are invented.
                var none = SourcePages.Read( await ContentsBook( ContentsNavigation ).ConfigureAwait( false ) );
                Check( none is { Origin: SourcePageOrigin.None, Pages.IsEmpty: true, Unresolved: 0 }, "Source pages were invented for a book without any" );
                var markersOnly = await ContentsBook( ContentsNavigation ).ConfigureAwait( false );
                Check( SourcePages.Read( markersOnly, path => path == "a.xhtml" ? marked : markersOnly.GetDocumentSource( path ) ) is { Origin: SourcePageOrigin.Markers, Pages.Length: 2 }, "Markers alone are not read as source pages" );
            } ).ConfigureAwait( false );
    }
}
