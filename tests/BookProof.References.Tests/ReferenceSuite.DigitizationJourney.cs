using Xunit;

namespace Vipl.BookProof.References.Tests;

public sealed partial class ReferenceSuite
{
    private const string LogicPassage = "Gedanken ohne Inhalt sind leer, Anschauungen ohne Begriffe sind blind.";

    // Issue #428, representative scenario 1: "Digitize a printed Kant edition containing A/B markers and edition-specific page numbers. Preserve and
    // verify those markers against the scan, edit the EPUB, navigate to A51/B75, and copy a quotation with the appropriate locator." Other checks
    // protect the steps alone. Here one page read by OCR, with a misread A 5l and a word broken after the markers, goes through all of them.
    [ Fact( DisplayName = "A scanned page with A51 and B75 leads to a quotation with both locators after verification, a correction, a reopened project and an exported EPUB" ) ]
    public async Task DigitizationLeadsToQuotation()
    {
        const string chapter = "logik.xhtml", misread = "Tugend", corrected = "Tugenden";
        var token = TestContext.Current.CancellationToken;
        var project = new ReviewProject
        {
            After = await ChapterBook( ( chapter, $"<p id='p1'>Keine dieser {misread} ist der anderen vorzuziehen. {LogicPassage}</p>\n<p id='p2'>Daher ist es eben so notwendig.</p>" ) ),
            PdfContent = [ .. CaptureScanBytes ]
        };
        var session = new EditingSession( project );
        session.ChangeReferences( project.References, CaptureDefinitions() );
        var scan = ScanIdentity( CaptureScanBytes );
        PdfTextLayer pages = new( [ "75\nA 5l B 75 Ge-\ndanken ohne Inhalt sind leer, Anschauun-\ngen ohne Begriffe sind blind." ] );
        var markers = new[] { KantA, KantB, MeinerPages }.SelectMany( scheme => ScanMarkerReader.Read( pages, scheme, ct: token ).Markers ).ToImmutableArray();
        var imported = ReferenceCapture.Import( project.References, project.After, markers, scan, "kant-kdrv-meiner", ct: token );
        Assert.All( imported.Markers.Take( 2 ), marker => Assert.Equal( ScanMarkerPlacementStatus.Placed, marker.Placement ) );
        session.ChangeReferences( project.References, imported.Library );

        var a51 = project.References.Coordinates.Single( coordinate => coordinate.Scheme == KantA.Id );
        Assert.True( a51.Provenance!.Misread( KantA, a51.Label ) );
        session.ChangeReferences( project.References, ReferenceCapture.Verify( project.References, a51.Id ) );
        LeadsToPassage( project );

        var buffer = session.Open( BookSide.Revision, chapter );
        session.UpdateDraft( buffer, buffer.Draft.Replace( misread, corrected, StringComparison.Ordinal ) );
        await session.ApplyDraftsAsync( ct: token );
        LeadsToPassage( project );
        await session.UndoAsync( ct: token );
        LeadsToPassage( project );
        await session.RedoAsync( ct: token );

        await WithTemporaryProjectAsync( async path =>
        {
            var reopened = await ReopenAtAsync( project, path );
            Assert.Contains( corrected, reopened.After!.GetDocumentSource( chapter ), StringComparison.Ordinal );
            Assert.Equal( CaptureScanBytes, reopened.PdfContent.ToArray() );
            LeadsToPassage( reopened );
            var verified = reopened.References.Coordinates.Single( coordinate => coordinate.Id == a51.Id ).Provenance;
            Assert.True( verified is { Certainty: ReferenceCertainty.Verified, Evidence: "A 5l", PrintedPage: "75", PdfPage: 1 } && verified.Scan == scan );
        } );

        // A reader without BookProof finds the label in the text of the exported book.
        var exported = await ReferenceExport.ExportAsync( project.After, project.References, KantA.Id, pageList: false, ct: token );
        var published = await Book.LoadBytesAsync( "logik.epub", exported.Bytes, ct: token );
        Assert.Contains( "[A51]" + LogicPassage, published.Documents[ 0 ].Dom.Body!.TextContent.Replace( "[A51] ", "[A51]", StringComparison.Ordinal ), StringComparison.Ordinal );
        return;

        void LeadsToPassage( ReviewProject current )
        {
            var book = current.After!;
            var source = book.GetDocumentSource( chapter );
            var start = OffsetOf( source, LogicPassage );
            foreach ( var ( scheme, label ) in new[] { ( KantA, "A51" ), ( KantB, "B75" ) } )
            {
                Assert.Equal( start, ReferenceNavigation.Search( book, current.References, label, scheme.Id, ct: token ).Single().Span?.Start.Offset );
            }

            var quotation = ReferenceNavigation.Quote( book, current.References, [ KantA.Id, KantB.Id ], chapter, source, start, start + LogicPassage.Length, ct: token );
            Assert.Equal( LogicPassage, quotation.Text );
            Assert.Equal( [ "A51", "B75" ], quotation.Citations.Select( citation => citation.Text ) );
        }
    }

    // Issue #428, pillar 3: "Integrate reference extraction and verification into the OCR/LLM/Compare pipeline so scholarly locators survive digitization."
    // OCR writes a broken word with a hyphen and a line end, a PDF text layer with a soft hyphen. The marker before it must find its place whether
    // or not the hyphen belongs to the word.
    [ Theory( DisplayName = "A scan marker finds its place across a word broken at the end of a line" ) ]
    [ InlineData( "A 19 Die transzen¬ \r\n dentale Ästhetik ist", "Die transzendentale Ästhetik ist", "Die transzen\u00ADdentale Ästhetik ist" ) ]
    [ InlineData( "A 19 Ein raum-\nzeitliches Ding ist", "Ein raum-zeitliches Ding ist", "Ein raum\u00ADzeitliches Ding ist" ) ]
    public Task BrokenWordPlacement( string page, string text, string context ) => PlacesMarkerAsync( page, text, context );

    // The same requirement for a scan with a text layer: the compound keeps its hyphen in the book although the layer has a soft hyphen.
    [ Fact( DisplayName = "A scan marker finds a compound that a PDF text layer breaks with a soft hyphen" ) ]
    public Task SoftHyphenPlacement() => PlacesMarkerAsync( "A 19 Ein raum\u00AD\nzeitliches Ding ist", "Ein raum-zeitliches Ding ist", "Ein raum\u00ADzeitliches Ding ist" );

    // The other half of the same requirement: a dash between two words, or a capital after the break, must not join two words into one.
    [ Theory( DisplayName = "A dash or a capital at a line break keeps two words apart after a scan marker" ) ]
    [ InlineData( "A 19 Der Raum -\nund die Zeit", "Der Raum - und die Zeit", "Der Raum und die Zeit" ) ]
    [ InlineData( "A 19 Die Kant-\nLaplacesche Theorie ist", "Die Kant-Laplacesche Theorie ist", "Die Kant Laplacesche Theorie ist" ) ]
    public Task SeparateWordPlacement( string page, string text, string context ) => PlacesMarkerAsync( page, text, context );

    /// <summary>Reads the one marker of a page and places it in a book with the text; the anchor must quote exactly that text.</summary>
    private static async Task PlacesMarkerAsync( string page, string text, string context )
    {
        var token = TestContext.Current.CancellationToken;
        var marker = ScanMarkerReader.Read( new( [ page ] ), KantA, ct: token ).Markers.Single();
        Assert.Equal( context, marker.Context );
        var placement = ScanMarkerPlacements.Place( await ChapterBook( ( "one.xhtml", $"<p id='p'>{text} hier.</p>" ) ), marker.Context, ct: token );
        Assert.Equal( ScanMarkerPlacementStatus.Placed, placement.Status );
        Assert.Equal( text, placement.Anchor?.Text );
    }
}
