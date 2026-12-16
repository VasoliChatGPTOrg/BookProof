using Vipl.BookProof.Core;
using Vipl.BookProof.EpubNavigation;
using NavigationRules = Vipl.BookProof.Navigation.ContentsNavigation;

namespace Vipl.BookProof.Navigation.Tests;

// #650 and #667. Preserve the original CoreSuite.ReadingContents cases and assertions with their owner.
internal sealed partial class NavigationSuite
{
    private async Task ReadingContents()
    {
        // Issue #365: Contents navigation is distinct from Resources; this protects following the table of contents
        // into the book and the fallback to spine headings with stable anchors.
        await Test( "Reading contents follow the table of contents into the book and fall back to spine headings with stable anchors",
            async () =>
            {
                var listed = BookContents.Read( await ContentsBook( ContentsNavigation ) );
                Check( Lists( listed, ( "First chapter", "a.xhtml", null, 0 ), ( "Detail", "a.xhtml", "detail", 1 ), ( "Second chapter", "b.xhtml", null, 0 ) ),
                    "The table of contents was not read as reading contents: " + string.Join( "; ", listed ) );

                // Without a table of contents the spine documents speak through their headings; other resources are not contents.
                const string landmarksOnly = "<html xmlns='http://www.w3.org/1999/xhtml' xmlns:epub='http://www.idpf.org/2007/ops'><head><title>N</title></head><body><nav epub:type='landmarks'><ol><li><a href='a.xhtml'>Start</a></li></ol></nav></body></html>";
                var book = await ContentsBook( landmarksOnly );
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
            } );

        // Issue #436: the reading contents filter with ancestors, show the path to an entry, mark missing targets and
        // keep a back and forward history; this protects those behaviours and the bound on the history.
        await Test( "Contents navigation filters with ancestors, names the path to an entry, finds the entry being read, marks missing targets and keeps a bounded back and forward history",
            async () =>
            {
                var book = await ContentsBook( ContentsNavigation );
                var entries = BookContents.Read( book );
                Check( BookContents.Listed( book ), "A book with a table of contents is not reported as listed" );
                Check( NavigationRules.Filter( entries, " " ).SequenceEqual( [ 0, 1, 2 ] ), "An empty filter hides entries" );
                Check( NavigationRules.Filter( entries, " DETAIL " ).SequenceEqual( [ 0, 1 ] ), "A match is shown without the entry it stands under" );
                Check( NavigationRules.Filter( entries, "second" ).SequenceEqual( [ 2 ] ) && NavigationRules.Filter( entries, "absent" ).IsEmpty, "The filter does not keep exactly the matching entries" );
                Check( NavigationRules.Breadcrumb( entries, 1 ).SequenceEqual( [ 0, 1 ] ) && NavigationRules.Breadcrumb( entries, 2 ).SequenceEqual( [ 2 ] )
                    && NavigationRules.Breadcrumb( entries, - 1 ).IsEmpty && NavigationRules.Breadcrumb( entries, 3 ).IsEmpty,
                    "The path to an entry is wrong" );
                Check( NavigationRules.Find( entries, "a.xhtml", "detail", null ) == 1 && NavigationRules.Find( entries, "a.xhtml", "other", null ) == - 1,
                    "An entry is not found by its exact place" );
                Check( NavigationRules.MissingAnchors( entries, book.GetDocumentSource ).IsEmpty, "An existing target is reported missing" );

                var broken = await ContentsBook( ContentsNavigation.Replace( "a.xhtml#detail", "a.xhtml#gone", StringComparison.Ordinal ) );
                Check( NavigationRules.MissingAnchors( BookContents.Read( broken ), broken.GetDocumentSource ).SequenceEqual( [ 1 ] ), "A missing target element is not reported" );

                // Without a table of contents the place inside a document selects the heading it stands under.
                const string landmarksOnly = "<html xmlns='http://www.w3.org/1999/xhtml' xmlns:epub='http://www.idpf.org/2007/ops'><head><title>N</title></head><body><nav epub:type='landmarks'><ol><li><a href='a.xhtml'>Start</a></li></ol></nav></body></html>";
                var unlisted = await ContentsBook( landmarksOnly );
                var headings = BookContents.Read( unlisted );
                Check( !BookContents.Listed( unlisted ), "Headings are reported as a table of contents" );
                Check( NavigationRules.Current( headings, "b.xhtml", null ) == 1 && NavigationRules.Current( headings, "b.xhtml", headings[ 2 ].SourceOffset ) == 2
                    && NavigationRules.Current( headings, "b.xhtml", headings[ 2 ].SourceOffset - 1 ) == 1 && NavigationRules.Current( headings, "extra.xhtml", 0 ) == - 1,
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
            } );
    }

    private async Task NotesOfABook()
    {
        await Test( "The notes of a book list every reference with its note across documents, name missing notes and unidentified references, and add unreferenced notes",
            async () =>
            {
                var book = await ContentsBook( ContentsNavigation );
                const string open = "<html xmlns='http://www.w3.org/1999/xhtml' xmlns:epub='http://www.idpf.org/2007/ops'><head><title>N</title></head><body>";
                await book.ReplaceDocumentSourceAsync( "a.xhtml", open + "<p>One<a id='r1' epub:type='noteref' href='#n1'>1</a> lost<a id='r2' epub:type='noteref' href='#gone'>2</a> far<a id='r3' role='doc-noteref' href='b.xhtml#e1'>3</a> bare<a epub:type='noteref' href='#n1'>4</a></p>"
                                                                       + "<aside id='n1' epub:type='footnote'><p>First   note\n text</p></aside><aside id='alone' epub:type='footnote'><p>Nobody refers here</p></aside></body></html>" );
                await book.ReplaceDocumentSourceAsync( "b.xhtml", open + "<section epub:type='endnotes'><ol><li id='e1' epub:type='endnote'><p>" + new string( 'x', 200 ) + "</p></li></ol></section></body></html>" );
                var notes = BookNotes.Read( book );
                Check( notes.Select( note => ( note.Kind, note.Label, note.ReferenceId, note.NotePath, note.NoteId, note.Problem ) ).SequenceEqual( new[]
                    {
                        ( NoteKind.Footnote, "1", "r1", "a.xhtml", "n1", NoteProblem.None ),
                        ( NoteKind.Unknown, "2", "r2", null, null, NoteProblem.MissingNote ),
                        ( NoteKind.Endnote, "3", "r3", "b.xhtml", "e1", NoteProblem.None ),
                        ( NoteKind.Footnote, "4", null, "a.xhtml", "n1", NoteProblem.UnidentifiedReference ),
                        ( NoteKind.Footnote, "", null, "a.xhtml", "alone", NoteProblem.Unreferenced )
                    } ),
                    "Notes: " + string.Join( "; ", notes ) );
                Check( notes[ 0 ].Text == "First note text" && notes[ 0 ].ReferencePath == "a.xhtml" && notes[ 2 ].Text.Length == 141 && notes[ 2 ].Text.EndsWith( '…' ) && notes[ 4 ].ReferencePath is null,
                    "Note excerpts or positions are wrong" );
            } );
    }
}
