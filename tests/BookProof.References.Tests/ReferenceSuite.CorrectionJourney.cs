using Vipl.BookProof.EpubNavigation;
using Xunit;

namespace Vipl.BookProof.References.Tests;

public sealed partial class ReferenceSuite
{
    // Issue #428, representative scenario 3: "Correct a reconstructed EPUB without losing its notes, citations, original pagination or verified source
    // links; export and reopen the EPUB." Other checks protect each of them alone. Here one word is corrected before all four in the same paragraph,
    // and all four are looked up again after the correction, after Undo and Redo, in the reopened project and in the exported book.
    [ Fact( DisplayName = "A corrected book keeps its note, citation, printed page and scan evidence through Undo, a reopened project and an exported EPUB" ) ]
    public async Task CorrectionKeepsScholarlyLinks()
    {
        const string chapter = "chapter.xhtml", notes = "notes.xhtml", wrong = "Feler", passage = "Absatz über Raum", cited = "(Kant 1781)";
        const string source = $"Erster {wrong} im {passage} {cited}";
        var token = TestContext.Current.CancellationToken;
        var project = new ReviewProject
        {
            After = await ChapterBook(
                ( chapter, $"<p id='a'>Erster {wrong} im <span id='p19' role='doc-pagebreak' aria-label='19'></span>{passage} {cited}<a id='ref' role='doc-noteref' href='{notes}#note'>1</a>.</p>" ),
                ( notes, "<aside id='note' role='doc-footnote'><p>Eine Anmerkung.</p></aside>" ) )
        };
        var session = new EditingSession( project );
        var works = CitedWorks();
        session.ChangeCitations( project.Citations, works with
        {
            Occurrences = [ works.Occurrences.Single() with
            {
                Anchor = new( chapter, "a", cited, OffsetOf( source, cited ) )
            } ]
        } );
        var evidence = new ReferenceProvenance( ReferenceCertainty.Observed )
        {
            Source = "kant-kdrv-1781",
            Scan = PrivateScan,
            PdfPage = 3,
            Evidence = PrivateEvidence
        };
        session.ChangeReferences( project.References,
            new()
            {
                Works = [ new( "kant-kdrv", "Kritik der reinen Vernunft" ) ],
                Sources = [ new( "kant-kdrv-1781", "kant-kdrv", "Erste Auflage" ) ],
                Schemes = [ KantA ],
                Coordinates = [ Coordinate( KantA, Label( "19" ), chapter, "a", passage, OffsetOf( source, passage ) ) with
            {
                Provenance = evidence
            } ]
            } );
        Keeps( project );

        var buffer = session.Open( BookSide.Revision, chapter );
        session.UpdateDraft( buffer, buffer.Draft.Replace( wrong, "Fehler", StringComparison.Ordinal ) );
        await session.ApplyDraftsAsync( ct: token );
        Keeps( project );
        await session.UndoAsync( ct: token );
        Keeps( project );
        await session.RedoAsync( ct: token );
        Keeps( project );
        var corrected = project.After.GetDocumentSource( chapter );
        Assert.Contains( "Fehler", corrected, StringComparison.Ordinal );

        await WithTemporaryProjectAsync( async path =>
        {
            var reopened = await ReopenAtAsync( project, path );
            Assert.Equal( corrected, reopened.After!.GetDocumentSource( chapter ) );
            Keeps( reopened );
        } );

        // The scan evidence stays in the project. What a reader of the book needs has to stand in the EPUB itself.
        var exported = await Book.LoadBytesAsync( "corrected.epub", await project.After.ExportBytesAsync( ct: token ), ct: token );
        Assert.Equal( corrected, exported.GetDocumentSource( chapter ) );
        ReadsAsBefore( exported );
        Assert.Contains( $"{passage} {cited}", exported.Documents[ 0 ].Dom.Body!.TextContent, StringComparison.Ordinal );
        return;

        void Keeps( ReviewProject current )
        {
            var book = current.After!;
            ReadsAsBefore( book );
            Assert.Equal( CitationAnchorStatus.Resolved, CitationAnchors.Resolve( book, current.Citations.Occurrences.Single().Anchor ).Status );
            Assert.Equal( evidence, current.References.Coordinates.Single().Provenance );
            var found = ReferenceNavigation.Search( book, current.References, "A19", KantA.Id, ct: token ).Single();
            Assert.Equal( OffsetOf( book.GetDocumentSource( chapter ), passage ), found.Span?.Start.Offset );
        }

        static void ReadsAsBefore( Book book )
        {
            Assert.True( BookNotes.Read( book ).Single() is { ReferenceId: "ref", NotePath: notes, NoteId: "note", Problem: NoteProblem.None } );
            Assert.True( SourcePages.Read( book ).Pages.Single() is { Label: "19", Path: chapter } );
        }
    }
}
