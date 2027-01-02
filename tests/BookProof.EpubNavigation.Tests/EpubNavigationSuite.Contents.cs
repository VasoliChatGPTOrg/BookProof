using System.Collections.Immutable;
using System.Text;
using System.Xml.Linq;
using Vipl.BookProof.BookModel.Localization;
using Vipl.BookProof.Core.Localization;
using Vipl.BookProof.EpubNavigation.Localization;
using Xunit;

namespace Vipl.BookProof.EpubNavigation.Tests;

// #650 and #667. Preserve the original CoreSuite.TableOfContentsEditing cases and assertions with their owner.
public sealed partial class EpubNavigationSuite
{
    // #715. Compare the visible hierarchy independently of the original source indices.
    private static IEnumerable<( string Label, string Href, int Depth )> Hierarchy( TocForm form ) =>
        form.Entries.Select( entry => ( entry.Label, entry.Href, entry.Depth ) );

    private static ( EditingSession Session, TocForm Form, ImmutableArray<TocRow> Rows ) OpenContents( Book book )
    {
        var session = RevisionSession( book );
        var form = TableOfContents.Read( book );
        return ( session, form, TableOfContents.Rows( book, form, form.Entries ) );
    }

    private static async Task UndoNavigationEditsAsync( EditingSession session, string expected )
    {
        await session.UndoAsync( ct: TestContext.Current.CancellationToken );
        await session.UndoAsync( ct: TestContext.Current.CancellationToken );
        Assert.Equal( expected, session.Project.After!.GetDocumentSource( "nav.xhtml" ) );
    }

    // #734. A chapter follows the current chapter's whole contents subtree and can be removed with its link in one Undo.
    [ Fact( DisplayName = "Adding a chapter creates an editable paragraph and a sibling contents link that survive EPUB export" ) ]
    public async Task AddChapterAfterNestedContents()
    {
        const string path = "new-document.xhtml";
        const string title = "Chapter & more";
        var token = TestContext.Current.CancellationToken;
        var ( book, session ) = await ContentsSession();
        var original = TableOfContents.Read( book );
        var package = book.GetResourceSource( "package.opf" );
        Assert.Equal( path, await session.AddDocumentAsync( path, title, "a.xhtml", ct: token ) );
        VerifyChapter( session.Project.After! );
        VerifyChapter( await ReloadExportAsync( "added.epub", session.Project.After!, token ) );

        await session.UndoAsync( ct: token );
        var restored = session.Project.After!;
        Assert.False( restored.Resources.ContainsKey( path ) );
        Assert.Equal( package, restored.GetResourceSource( "package.opf" ) );
        Assert.Equal( original.Source, TableOfContents.Read( restored ).Source );
        Assert.Equal( [ "a.xhtml", "b.xhtml" ], restored.Documents.Select( document => document.Path ) );
        Assert.False( session.CanUndo );
        return;

        static void VerifyChapter( Book candidate )
        {
            Assert.Equal( [ "a.xhtml", path, "b.xhtml" ], candidate.Documents.Select( document => document.Path ) );
            var chapter = XDocument.Parse( candidate.GetDocumentSource( path ) );
            XNamespace xhtml = "http://www.w3.org/1999/xhtml";
            Assert.Equal( title, chapter.Descendants( xhtml + "title" ).Single().Value );
            var blocks = chapter.Descendants( xhtml + "body" ).Single().Elements().ToArray();
            Assert.Equal( [ xhtml + "h1", xhtml + "p" ], blocks.Select( block => block.Name ) );
            Assert.Equal( title, blocks[ 0 ].Value );
            Assert.Empty( blocks[ 1 ].Nodes() );
            var contents = TableOfContents.Read( candidate );
            Assert.Equal( [ ( "First chapter", "a.xhtml", 0 ), ( "Detail", "a.xhtml#detail", 1 ), ( title, path, 0 ), ( "Second chapter", "b.xhtml", 0 ) ],
                Hierarchy( contents ) );
            Assert.All( TableOfContents.Rows( candidate, contents, contents.Entries ), row => Assert.Null( row.Problem ) );
        }
    }

    // #734. Readers using the legacy map must see the same sibling as EPUB 3 readers, including after export.
    [ Theory( DisplayName = "A chapter follows the previous NCX subtree and keeps shared play order consistent with page targets" ) ]
    [ InlineData( true ), InlineData( false ) ]
    public async Task InsertChapterInLegacyContents( bool numbered )
    {
        const string ncx = "legacy/toc.ncx";
        const string manifest = "<item id='ncx' href='legacy/toc.ncx' media-type='application/x-dtbncx+xml'/>";
        var token = TestContext.Current.CancellationToken;
        var book = await ContentsBook( ContentsNavigation );
        var package = book.GetResourceSource( "package.opf" ).Replace( "</manifest>", manifest + "</manifest>", StringComparison.Ordinal );
        var original = Map( 3 );
        book.Resources[ "package.opf" ] = [ .. Encoding.UTF8.GetBytes( package ) ];
        book.Resources[ ncx ] = [ .. Encoding.UTF8.GetBytes( original ) ];
        var session = RevisionSession( book );
        await session.AddDocumentAsync( "middle.xhtml", "A & B", "a.xhtml", ct: token );
        var reopened = await ReloadExportAsync( "legacy.epub", session.Project.After!, token );
        var updated = reopened.GetResourceSource( ncx );
        var expected = Hierarchy( TableOfContents.Read( reopened ) ).Select( entry => ( entry.Label, "../" + entry.Href, entry.Depth ) );
        Assert.Equal( expected, NcxContents.ReadEntries( updated ).Select( entry => ( entry.Label, entry.Href, entry.Depth ) ) );
        var play = numbered ? " playOrder=\"3\"" : "";
        var inserted = $"""<n:navPoint id="bookproof-chapter"{play}><n:navLabel><n:text>A &amp; B</n:text></n:navLabel><n:content src="../middle.xhtml"/></n:navPoint>""";
        Assert.Equal( Map( 4 ).Replace( "<!--boundary-->", inserted + "<!--boundary-->", StringComparison.Ordinal ), updated );
        await session.UndoAsync( ct: token );
        Assert.Equal( original, session.Project.After!.GetResourceSource( ncx ) );
        return;

        string Order( int order ) => numbered ? FormattableString.Invariant( $" playOrder='{order}'" ) : "";

        string Map( int second ) => $"""
            <n:ncx xmlns:n='http://www.daisy.org/z3986/2005/ncx/' version='2005-1'>
              <n:navMap>
                <n:navPoint id='a'{Order( 1 )}><n:navLabel><n:text>First chapter</n:text></n:navLabel><n:content src='../a.xhtml'/>
                  <n:navPoint id='detail'{Order( 2 )}><n:navLabel><n:text>Detail</n:text></n:navLabel><n:content src='../a.xhtml#detail'/></n:navPoint>
                </n:navPoint><!--boundary-->
                <n:navPoint id='b'{Order( second )}><n:navLabel><n:text>Second chapter</n:text></n:navLabel><n:content src='../b.xhtml'/></n:navPoint>
              </n:navMap>
              <n:pageList><n:pageTarget id='page' type='normal'{Order( second )}><n:navLabel><n:text>2</n:text></n:navLabel><n:content src='../b.xhtml'/></n:pageTarget></n:pageList>
            </n:ncx>
            """;
    }

    // #755. Moving a chapter changes the spine, not the author's contents order, labels, nesting or fragment links.
    [ Fact( DisplayName = "A spine move survives EPUB export with both chapter anchors intact and one Undo restores reading order" ) ]
    public async Task ReopenMovedSpineChapter()
    {
        var token = TestContext.Current.CancellationToken;
        var book = await ContentsBook( ContentsNavigation.Replace( "b.xhtml", "b.xhtml#section", StringComparison.Ordinal ) );
        var ( session, original, rows ) = OpenContents( book );
        await session.MoveInSpineAsync( "b.xhtml", - 1, ct: token );
        var reopened = await ReloadExportAsync( "moved.epub", session.Project.After!, token );
        Assert.Equal( [ "b.xhtml", "a.xhtml" ], reopened.Documents.Select( document => document.Path ) );
        var moved = VerifyContents( reopened );
        Assert.Equal( [ 2, 2, 1 ], moved.Select( row => row.SpineIndex ) );
        Assert.True( moved[ 2 ].BeforePreviousInSpine );

        await session.UndoAsync( ct: token );
        var restored = session.Project.After!;
        Assert.Equal( [ "a.xhtml", "b.xhtml" ], restored.Documents.Select( document => document.Path ) );
        Assert.Equal<TocRow>( rows, VerifyContents( restored ) );
        Assert.False( session.CanUndo );
        return;

        ImmutableArray<TocRow> VerifyContents( Book candidate )
        {
            var form = TableOfContents.Read( candidate );
            Assert.Equal( original.Source, form.Source );
            Assert.Equal( Hierarchy( original ), Hierarchy( form ) );
            var links = TableOfContents.Rows( candidate, form, form.Entries );
            Assert.All( links, row => Assert.Null( row.Problem ) );
            Assert.Equal( "Detail", candidate.FindDocument( "a.xhtml" )!.Dom.GetElementById( "detail" )!.TextContent );
            Assert.Equal( "Section", candidate.FindDocument( "b.xhtml" )!.Dom.GetElementById( "section" )!.TextContent );
            return links;
        }
    }

    // Issue #414 ("previous/next chapter distinct from previous/next heading"): the headings of one chapter, whether the contents name them or not, for the way from heading to heading.
    [ Fact( DisplayName = "The headings of a chapter have their text, their place, the anchor they have and a level below the highest of the chapter" ) ]
    public void ReadsHeadings()
    {
        const string source = "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Title</title></head><body><h3>The <i>first</i>\n   part</h3><p>Text</p><h5 id='deep'>Deeper</h5><h4 id=''>Between</h4><h3 id='empty'> </h3></body></html>";
        var headings = BookContents.Headings( "text/a.xhtml", source );
        Assert.Equal( [ ( "The first part", null, 0 ), ( "Deeper", "deep", 2 ), ( "Between", null, 1 ) ],
            headings.Select( heading => ( heading.Label, heading.ElementId, heading.Depth ) ) );
        Assert.Equal( [ "<h3>The", "<h5 id=", "<h4 id=" ], headings.Select( heading => source.Substring( heading.SourceOffset!.Value, 7 ) ) );
        Assert.All( headings, heading => Assert.Equal( "text/a.xhtml", heading.Path ) );
        Assert.Empty( BookContents.Headings( "text/a.xhtml", "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Title</title></head><body><p>Text only</p></body></html>" ) );
    }

    [ Fact( DisplayName = "The table of contents reads hierarchy, targets and spine order, rewrites only the toc list with original attributes and markup, refuses new broken entries and undoes as one step" ) ]
    public async Task ReadsContents()
    {
        var book = await ContentsBook( ContentsNavigation );
        var ( session, form, rows ) = OpenContents( book );
        Assert.True( form.NavigationPath == "nav.xhtml" && Hierarchy( form ).SequenceEqual( new[]
        {
            ( "First chapter", "a.xhtml", 0 ), ( "Detail", "a.xhtml#detail", 1 ), ( "Second chapter", "b.xhtml", 0 )
        } ) && rows.Select( row => row.SpineIndex ).SequenceEqual( new int?[] { 1, 1, 2 } ) && rows.All( row => row.Problem is null && !row.BeforePreviousInSpine ),
            "The table of contents was not read with its hierarchy, targets and spine order" );
        var reordered = TableOfContents.Rows( book, form, [ form.Entries[ 2 ], form.Entries[ 0 ] ] );
        Assert.True( !reordered[ 0 ].BeforePreviousInSpine && reordered[ 1 ].BeforePreviousInSpine && reordered.All( row => !row.Blocking ), "An entry before the previous one in reading order was not marked" );
        foreach ( var ( entries, problem ) in new ( TocEntry[], string )[]
        {
            ( [ .. form.Entries, new( "Missing", "missing.xhtml", 0 ) ], ErrorText.Format( BookModelErrors.ReferenceTargetIsNotAResourceInThisLoaded, "missing.xhtml" ) ),
            ( [ .. form.Entries, new( "Fragment", "b.xhtml#nowhere", 0 ) ], ErrorText.Format( EpubNavigationErrors.TableOfContentsFragmentIsMissing, "nowhere", "b.xhtml" ) ),
            ( [ .. form.Entries, new( "Extra", "extra.xhtml", 0 ) ], ErrorText.Format( EpubNavigationErrors.TableOfContentsTargetIsNotInTheSpine, "extra.xhtml" ) ),
            ( [ .. form.Entries, new( "Remote", "https://example.com/", 0 ) ], BookModelErrors.OnlyReferencesToResourcesInThisLoadedBookCan ),
            ( [ .. form.Entries, new( " ", "b.xhtml", 0 ) ], EpubNavigationErrors.EnterATableOfContentsLabel ),
            ( [ .. form.Entries, new( "Deep", "b.xhtml#section", 2 ) ], EpubNavigationErrors.TableOfContentsEntrySkipsALevel )
        }

        )
        {
            var version = session.ChangeVersion;
            string? refusal = null;
            try
            {
                await session.EditTableOfContentsAsync( form with
                {
                    Entries = [ .. entries ]
                }, ct: TestContext.Current.CancellationToken );
            }
            catch ( InvalidDataException error )
            {
                refusal = error.Message;
            }

            Assert.True( refusal?.EndsWith( problem, StringComparison.Ordinal ) == true && session.ChangeVersion == version && session.Project.After!.GetDocumentSource( "nav.xhtml" ) == form.Source,
                $"Expected the refusal '{problem}' but got '{refusal}'" );
        }

        await session.EditTableOfContentsAsync( form with
        {
            Entries = [ form.Entries[ 0 ], form.Entries[ 1 ], form.Entries[ 2 ] with
        {
            Label = "Chapter two"
        }, new( "Section", "b.xhtml#section", 1 ) ]
        },
            ct: TestContext.Current.CancellationToken );
        var written = session.Project.After!.GetDocumentSource( "nav.xhtml" );
        var reread = TableOfContents.Read( session.Project.After! );
        Assert.True( Hierarchy( reread ).SequenceEqual( new[]
        {
            ( "First chapter", "a.xhtml", 0 ), ( "Detail", "a.xhtml#detail", 1 ), ( "Chapter two", "b.xhtml", 0 ), ( "Section", "b.xhtml#section", 1 )
        } ) && written.Contains( "<li class=\"part\"><a class=\"chapter-link\" href=\"a.xhtml\">First <em>chapter</em></a>", StringComparison.Ordinal ) && written.Contains( "<nav epub:type=\"toc\" id=\"toc\"><h1>Contents</h1>", StringComparison.Ordinal ) && written.Contains( "<ol class=\"toc-list\">", StringComparison.Ordinal ) && written.Contains( "<nav epub:type=\"landmarks\"><ol><li><a epub:type=\"bodymatter\" href=\"a.xhtml\">Start</a></li></ol></nav>", StringComparison.Ordinal ) && session.Dirty,
            "The toc list was not rewritten with the original attributes, markup and other navs: " + written );
        await session.EditTableOfContentsAsync( reread with
        {
            Entries = [ reread.Entries[ 0 ], reread.Entries[ 1 ], reread.Entries[ 2 ] ]
        }, ct: TestContext.Current.CancellationToken );
        Assert.True( TableOfContents.Read( session.Project.After! ).Entries.Length == 3, "An entry was not removed" );
        await UndoNavigationEditsAsync( session, form.Source );
        var stale = form with
        {
            Source = form.Source + " "
        };
        var staleRefusal = "";
        try
        {
            await session.EditTableOfContentsAsync( stale, ct: TestContext.Current.CancellationToken );
        }
        catch ( InvalidOperationException error )
        {
            staleRefusal = error.Message;
        }

        Assert.True( staleRefusal == EpubNavigationErrors.TheTableOfContentsChangedBeforeItWasApplied, "A table of contents read from another source was applied" );
    }

    [ Fact( DisplayName = "A table of contents keeps problems it already had out of the way of unrelated changes" ) ]
    public async Task PreservesExistingProblems()
    {
        var book = await ContentsBook( ContentsNavigation.Replace( "b.xhtml\">Second chapter", "missing.xhtml\">Second chapter", StringComparison.Ordinal ) );
        var ( session, form, rows ) = OpenContents( book );
        Assert.True( rows[ 2 ].Problem is not null && !rows[ 2 ].Blocking, "An existing broken entry blocked the table" );
        await session.EditTableOfContentsAsync( form with
        {
            Entries = [ form.Entries[ 0 ] with
        {
            Label = "Renamed"
        }, form.Entries[ 1 ], form.Entries[ 2 ] ]
        },
            ct: TestContext.Current.CancellationToken );
        Assert.True( TableOfContents.Read( session.Project.After! ).Entries[ 0 ].Label == "Renamed", "An unrelated change was blocked by an existing problem" );
    }

    // Issue #435: source pages come from the EPUB page list and the page markers in reading order with the book's
    // own labels; this protects Roman and repeated labels, entries that lead nowhere and locating a reading place.
    [ Fact( DisplayName = "Source pages come from the page list and the page markers in reading order, keep Roman and repeated labels, count entries that lead nowhere and locate a reading place" ) ]
    public async Task ResolvesSourcePages()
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
        var book = await ContentsBook( navigation );
        var set = SourcePages.Read( book );
        Assert.True( set is { Origin: SourcePageOrigin.PageList, Unresolved: 2 } && set.Pages.Select( page => ( page.Label, page.Path, page.ElementId, page.Document ) ).SequenceEqual( [ ( "xii", "a.xhtml", "detail", 0 ), ( "12", "b.xhtml", "section", 1 ) ] ),
            "The page list was not read in reading order: " + string.Join( "; ", set.Pages ) + " unresolved " + set.Unresolved );
        // Markers the list does not name are pages too, with their own labels; a marker inside a paragraph keeps its exact place.
        const string marked = "<html xmlns='http://www.w3.org/1999/xhtml' xmlns:epub='http://www.idpf.org/2007/ops'><head><title>A</title></head><body><h1>A</h1>" + "<p id='detail'>Detail <span epub:type='pagebreak' role='doc-pagebreak' id='p13' aria-label='xii'></span>continues <span role='doc-pagebreak' title='15'></span>here</p></body></html>";
        var drafted = SourcePages.Read( book, path => path == "a.xhtml" ? marked : book.GetDocumentSource( path ) );
        Assert.True( drafted.Pages.Select( page => page.Label ).SequenceEqual( [ "xii", "xii", "15", "12" ] ) && drafted.Pages[ 1 ].Offset == marked.IndexOf( "<span epub", StringComparison.Ordinal ) && drafted.Pages[ 2 ].ElementId is null && drafted.Pages[ 1 ].Offset < drafted.Pages[ 2 ].Offset,
            "Markers of a draft were not read with repeated and nonconsecutive labels: " + string.Join( "; ", drafted.Pages ) );
        Assert.True( SourcePages.Find( drafted.Pages, " XII " ).SequenceEqual( [ 0, 1 ] ) && SourcePages.Find( drafted.Pages, "13" ).IsEmpty && SourcePages.Find( drafted.Pages, " " ).IsEmpty,
            "Pages are not found by their own labels" );
        var pages = drafted.Pages;
        Assert.True( SourcePages.Current( pages, 0, 0 ) == - 1 && SourcePages.Current( pages, 0, pages[ 1 ].Offset ) == 1 && SourcePages.Current( pages, 0, pages[ 2 ].Offset - 1 ) == 1 && SourcePages.Current( pages, 1, 0 ) == 2 && SourcePages.Current( pages, 2, 0 ) == 3,
            "The page of a reading place is wrong" );
        Assert.True( SourcePages.Neighbour( pages, 0, pages[ 1 ].Offset, true ) == 2 && SourcePages.Neighbour( pages, 0, pages[ 1 ].Offset, false ) == 0 && SourcePages.Neighbour( pages, 0, pages[ 0 ].Offset, false ) == - 1 && SourcePages.Neighbour( pages, 1, pages[ 3 ].Offset, true ) == - 1 && SourcePages.Neighbour( pages, - 1, - 1, true ) == 0,
            "The next or previous page is wrong" );
        // A book with neither a page list nor markers has no source pages; none are invented.
        var none = SourcePages.Read( await ContentsBook( ContentsNavigation ) );
        Assert.True( none is { Origin: SourcePageOrigin.None, Pages.IsEmpty: true, Unresolved: 0 }, "Source pages were invented for a book without any" );
        var markersOnly = await ContentsBook( ContentsNavigation );
        Assert.True( SourcePages.Read( markersOnly, path => path == "a.xhtml" ? marked : markersOnly.GetDocumentSource( path ) ) is { Origin: SourcePageOrigin.Markers, Pages.Length: 2 }, "Markers alone are not read as source pages" );
    }

    // #684 and #659. Preserve NavigationSuite.NotesOfABook, including all broken and cross-document references.
    [ Fact( DisplayName = "The notes of a book list every reference with its note across documents, name missing notes and unidentified references, and add unreferenced notes" ) ]
    public async Task ListsNoteReferences()
    {
        var book = await ContentsBook( ContentsNavigation );
        const string open = "<html xmlns='http://www.w3.org/1999/xhtml' xmlns:epub='http://www.idpf.org/2007/ops'><head><title>N</title></head><body>";
        await book.ReplaceDocumentSourceAsync( "a.xhtml", open + "<p>One<a id='r1' epub:type='noteref' href='#n1'>1</a> lost<a id='r2' epub:type='noteref' href='#gone'>2</a> far<a id='r3' role='doc-noteref' href='b.xhtml#e1'>3</a> bare<a epub:type='noteref' href='#n1'>4</a></p>" + "<aside id='n1' epub:type='footnote'><p>First   note\n text</p></aside><aside id='alone' epub:type='footnote'><p>Nobody refers here</p></aside></body></html>", ct: TestContext.Current.CancellationToken );
        await book.ReplaceDocumentSourceAsync( "b.xhtml", open + "<section epub:type='endnotes'><ol><li id='e1' epub:type='endnote'><p>" + new string( 'x', 200 ) + "</p></li></ol></section></body></html>", ct: TestContext.Current.CancellationToken );
        var notes = BookNotes.Read( book );
        Assert.True( notes.Select( note => ( note.Kind, note.Label, note.ReferenceId, note.NotePath, note.NoteId, note.Problem ) ).SequenceEqual( new[]
        {
            ( NoteKind.Footnote, "1", "r1", "a.xhtml", "n1", NoteProblem.None ),
            ( NoteKind.Unknown, "2", "r2", null, null, NoteProblem.MissingNote ),
            ( NoteKind.Endnote, "3", "r3", "b.xhtml", "e1", NoteProblem.None ),
            ( NoteKind.Footnote, "4", null, "a.xhtml", "n1", NoteProblem.UnidentifiedReference ),
            ( NoteKind.Footnote, "", null, "a.xhtml", "alone", NoteProblem.Unreferenced )
        } ),
            "Notes: " + string.Join( "; ", notes ) );
        Assert.True( notes[ 0 ].Text == "First note text" && notes[ 0 ].ReferencePath == "a.xhtml" && notes[ 2 ].Text.Length == 141 && notes[ 2 ].Text.EndsWith( '…' ) && notes[ 4 ].ReferencePath is null,
            "Note excerpts or positions are wrong" );
    }
}
