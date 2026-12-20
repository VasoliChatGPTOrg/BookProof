using System.Globalization;
using Vipl.BookProof.EpubNavigation;
using Xunit;

namespace Vipl.BookProof.References.Tests;

/// <summary>
/// Issue #686 (parent #605), transferred from #608's open point "reading exported markers back into coordinates (they are read as
/// markers only)". The fixtures are the #608 locator book with its exports and a hand-written chapter; as for every capture, nothing is
/// guessed for a marker of another scheme, no element ID is added (#607 owner decision) and no existing coordinate is overwritten.
/// </summary>
public sealed partial class ReferenceSuite
{
    private static string WrittenMarker( string id, ReferenceScheme scheme, string label ) =>
        $"<span{( id.Length > 0 ? $" id='{id}'" : "" )} {ReferenceExport.SchemeAttribute}='{scheme.Id}' {ReferenceExport.LabelAttribute}='{label}'>[{label}]</span>";

    private static string WrittenEnd( string id, string label ) => $"<span id='{id}' {ReferenceExport.SchemeAttribute}='{KantB.Id}' {ReferenceExport.EndAttribute}='{label}'></span>";

    /// <summary>
    /// A chapter with B markers as an export writes them and the cases an edited copy can hold: a marker of another scheme right after
    /// one, text without an element ID, a marker without an ID, a label the scheme does not read, a range inside one paragraph and a
    /// range whose end stands in a paragraph without an ID.
    /// </summary>
    private static Task<Book> MarkedChapter() => ChapterBook( ( "marked.xhtml",
        $"<p id='x'>{WrittenMarker( "m1", KantB, "B1" )}{WrittenMarker( "m2", KantA, "A1" )}Erste Worte hier.</p>\n" +
        $"<p>{WrittenMarker( "m3", KantB, "B2" )}Worte ohne Kennung.{WrittenEnd( "m4", "B2" )}</p>\n" +
        $"<p id='y'>{WrittenMarker( "", KantB, "B3" )}Dritte Worte.{WrittenMarker( "m5", KantB, "Seite" )}</p>\n" +
        $"<p id='z'>{WrittenMarker( "m6", KantB, "B4" )}Vierte Worte{WrittenEnd( "m7", "B4" )} und mehr.</p>\n" +
        $"<p id='w'>{WrittenMarker( "m8", KantB, "B5" )}Fünfte Worte.</p>\n<p>Loses Ende{WrittenEnd( "m9", "B5" )}</p>" ) );

    private static async Task<Book> ExportedCopy( ReferenceScheme scheme, bool pageList )
    {
        var exported = await ReferenceExport.ExportAsync( await LocatorBook(), LocatorSystems(), scheme.Id, pageList, TestContext.Current.CancellationToken );
        return await Book.LoadBytesAsync( "copy.epub", exported.Bytes, ct: TestContext.Current.CancellationToken );
    }

    private static BookMarkerCaptureResult Captured( ReferenceSystemLibrary library, Book book, ReferenceScheme scheme ) =>
        ReferenceBookMarkers.Capture( library, book, BookSide.Revision, scheme.Id, TestContext.Current.CancellationToken );

    // Issue #686: "portable round-trip" of #608's export. Protects that each reference marker of the chosen scheme in an exported copy
    // becomes an observed coordinate anchored by the text after it with the label as written as evidence, that an explicit range returns
    // with an end anchored by its last words (not by its own label), that the readings of an uncertain marker return as alternatives,
    // that the returned places are the places the markers stand at, that capturing again or for another scheme adds nothing, and that
    // a coordinate already at a marker's place is reported as a conflict instead of overwritten.
    [ Fact( DisplayName = "Exported reference markers return as coordinates with their range ends and uncertain readings, once, and only for their scheme" ) ]
    public async Task ExportedMarkersReturnAsCoordinates()
    {
        var copy = await ExportedCopy( KantB, pageList: false );
        var definitions = LocatorDefinitions();
        var captured = Captured( definitions, copy, KantB );
        captured.Library.Validate();
        Assert.True( captured is { Pages.IsEmpty: true, Unreadable.IsEmpty: true, UnreadableReferences.IsEmpty: true, OtherSchemes.IsEmpty: true, Unplaced: 0, EndsLost: 0, References.Length: 4 }
            && captured.References.All( marker => marker is { Outcome: ScanMarkerOutcome.Added, Placement: ReferenceCaretStatus.Placed } ),
            "The four B markers were not added at places: " + string.Join( " | ", captured.References ) );

        var byLabel = captured.Library.Coordinates.ToDictionary( coordinate => KantB.Format( coordinate.Label ) );
        Assert.Equal( [ "B33", "B34", "B75", "B76" ], byLabel.Keys.Order( StringComparer.Ordinal ) );
        Assert.Equal( new CitationAnchor( LocatorChapterOne, "a", "Erster Absatz über Raum", "[B33]".Length ), byLabel[ "B33" ].Anchor );
        Assert.Equal( new ReferenceProvenance( ReferenceCertainty.Observed )
        {
            Source = KantB.Source,
            Evidence = "B33"
        }, byLabel[ "B33" ].Provenance );
        Assert.True( byLabel[ "B33" ] is { End: null, Alternatives.IsEmpty: true, Side: BookSide.Revision }, "A milestone returned as a range or as uncertain" );
        Assert.Equal( new CitationAnchor( LocatorChapterOne, "b", "Zweiter Absatz über Zeit.", "[B34]".Length ), byLabel[ "B34" ].End );
        Assert.Equal( [ Label( "78" ) ], byLabel[ "B76" ].Alternatives );
        Assert.Equal( new CitationAnchor( LocatorChapterTwo, "e", "Fünfter Absatz mit & Zeichen und Betonung", "[B76 / B78]".Length ), byLabel[ "B76" ].Anchor );

        var source = copy.GetDocumentSource( LocatorChapterOne );
        var range = Assert.Single( ReferenceMap.Build( copy, captured.Library, KantB.Id, TestContext.Current.CancellationToken ).Extents, extent => extent.Coordinate.Id == byLabel[ "B34" ].Id );
        Assert.True( range.Start.Offset == OffsetOf( source, "Zweiter Absatz" ) && range.End.Offset == OffsetOf( source, "über Zeit." ) + "über Zeit.".Length,
            $"The returned range does not run from its marker to its end marker: {range.Start} to {range.End}" );

        var again = Captured( captured.Library, copy, KantB );
        Assert.True( again.Library == captured.Library && again.Count( ScanMarkerOutcome.AlreadyCaptured ) == 4, "Capturing the markers again changed the library" );
        var other = Captured( definitions, copy, KantA );
        Assert.True( other is { References.IsEmpty: true, Pages.IsEmpty: true, OtherSchemes.Length: 4 } && other.Library == definitions, "Markers of another scheme were captured" );

        var occupied = definitions with
        {
            Coordinates = [ Coordinate( KantB, Label( "99" ), LocatorChapterTwo, "d", "Vierter Absatz der zweiten Auflage", "[B75]".Length ) ]
        };
        var conflict = Captured( occupied, copy, KantB );
        Assert.True( conflict.Count( ScanMarkerOutcome.Conflict ) == 1 && conflict.Count( ScanMarkerOutcome.Added ) == 3
            && conflict.Library.Coordinates.Contains( occupied.Coordinates[ 0 ] ), "A marker overwrote the coordinate at its place" );
    }

    // Issue #686: "portable round-trip". Protects that exporting a book that already carries the scheme's markers (an exported copy
    // opened as the revision, its markers read back into coordinates) writes none of them a second time: the documents stay as the
    // book has them and the report counts the kept markers; a coordinate added since gets its marker, once, beside the kept ones;
    // and a copy exported with a page list keeps its page breaks and that list.
    [ Fact( DisplayName = "Exporting a book that already carries the scheme's markers keeps them and writes only the new ones" ) ]
    public async Task CarriedMarkersAreNotWrittenTwice()
    {
        var ct = TestContext.Current.CancellationToken;
        var copy = await ExportedCopy( KantB, pageList: false );
        var captured = Captured( LocatorDefinitions(), copy, KantB ).Library;

        var again = await ReferenceExport.ExportAsync( copy, captured, KantB.Id, pageList: false, ct );
        var reopened = await Book.LoadBytesAsync( "again.epub", again.Bytes, ct: ct );
        Assert.All( [ LocatorChapterOne, LocatorChapterTwo, LocatorGreek ], path => Assert.Equal( copy.GetDocumentSource( path ), reopened.GetDocumentSource( path ) ) );
        Assert.True( again.Report is { Markers: 0, Carried: 4, RangeEnds: 0 }, "The export did not report the four markers as kept: " + again.Report );
        Assert.Contains( string.Format( CultureInfo.CurrentCulture, ReferenceUiText.ReferenceExportCarried, 4 ), again.Report.Describe( captured ), StringComparison.Ordinal );

        var extended = captured with
        {
            Coordinates = captured.Coordinates.Add( Coordinate( KantB, Label( "99" ), LocatorChapterOne, "c", "Dritter Absatz" ) )
        };
        var added = await ReferenceExport.ExportAsync( copy, extended, KantB.Id, pageList: false, ct );
        var labels = ReferenceExport.Read( await Book.LoadBytesAsync( "added.epub", added.Bytes, ct: ct ) ).Select( marker => marker.Label );
        Assert.Equal( [ "B33", "B34", "B99", "B75", "B76" ], labels );
        Assert.True( added.Report is { Markers: 1, Carried: 4 }, "The export did not write the one new marker beside the kept ones: " + added.Report );

        // A copy exported with a page list keeps its page breaks and its page list as they are.
        var paged = await ExportedCopy( KantA, pageList: true );
        var pagedAgain = await ReferenceExport.ExportAsync( paged, Captured( LocatorDefinitions(), paged, KantA ).Library, KantA.Id, pageList: true, ct );
        Assert.True( pagedAgain.Report is { Markers: 0, Carried: 6, PageListEntries: 0, PageList: ReferencePageListOutcome.ExistingPagination },
            "The export did not keep the page breaks of the copy: " + pagedAgain.Report );
        Assert.Equal( SourcePages.Read( paged ).Pages, SourcePages.Read( await Book.LoadBytesAsync( "paged.epub", pagedAgain.Bytes, ct: ct ) ).Pages );
    }

    // Issue #686: "portable round-trip" together with "page-break capture". Protects that a page break an export wrote for the scheme,
    // which the book's page list also names, is taken once as the reference marker and not again as a page of the book.
    [ Fact( DisplayName = "An exported page break of the scheme is captured once, not as a reference marker and again as a page" ) ]
    public async Task ExportedPageBreaksAreCapturedOnce()
    {
        var copy = await ExportedCopy( KantA, pageList: true );
        Assert.Equal( 5, SourcePages.Read( copy ).Pages.Length );

        var captured = Captured( LocatorDefinitions(), copy, KantA );
        captured.Library.Validate();
        Assert.True( captured is { Pages.IsEmpty: true, Unreadable.IsEmpty: true, References.Length: 6, Unplaced: 0 }
            && captured.Count( ScanMarkerOutcome.Added ) == 6 && captured.Library.Coordinates.Length == 6,
            "The exported pages were not captured once each: " + string.Join( " | ", captured.References ) );
        Assert.Equal( [ "A19", "A20", "A21", "A51", "A52", "A53" ], captured.Library.Coordinates.Select( coordinate => KantA.Format( coordinate.Label ) ) );
    }

    // Issue #686: "portable round-trip". Protects the cases an edited copy can hold: a marker of another scheme directly after a marker
    // is passed over so the label is anchored by the book's text; a label without a named place, a marker without an ID and a range
    // whose end cannot be anchored are kept as an unplaced label or a milestone and reported, never guessed; a label the scheme does
    // not read is reported; and the workbench names all of it and commits the capture as one Undo step without touching the book.
    [ Fact( DisplayName = "Edited reference markers are captured where they can be anchored and reported where they cannot, in one Undo step" ) ]
    public async Task EditedMarkersAreReported()
    {
        var book = await MarkedChapter();
        var definitions = LocatorDefinitions();
        var captured = Captured( definitions, book, KantB );
        captured.Library.Validate();
        var byLabel = captured.References.ToDictionary( marker => marker.Marker.Label, marker => ( Result: marker, Coordinate: captured.Library.Coordinates.Single( coordinate => coordinate.Id == marker.Coordinate ) ) );
        Assert.Equal( new CitationAnchor( "marked.xhtml", "x", "Erste Worte hier", "[B1][A1]".Length ), byLabel[ "B1" ].Coordinate.Anchor );
        Assert.True( byLabel[ "B2" ] is { Result: { Placement: ReferenceCaretStatus.NoElementId, End: ReferenceCaretStatus.NoElementId }, Coordinate: { Anchor: null, End: null } },
            "A marker in text without an element ID was placed: " + byLabel[ "B2" ] );
        Assert.True( byLabel[ "B3" ] is { Result.Placement: ReferenceCaretStatus.NoText, Coordinate.Anchor: null }, "A marker without an ID was placed: " + byLabel[ "B3" ] );
        Assert.True( byLabel[ "B4" ].Result is { Placement: ReferenceCaretStatus.Placed, End: ReferenceCaretStatus.Placed }, "The range in one paragraph was not placed: " + byLabel[ "B4" ] );
        Assert.Equal( new CitationAnchor( "marked.xhtml", "z", "Vierte Worte", "[B4]".Length ), byLabel[ "B4" ].Coordinate.End );
        Assert.True( byLabel[ "B5" ] is { Result: { Placement: ReferenceCaretStatus.Placed, End: ReferenceCaretStatus.NoElementId }, Coordinate: { Anchor: not null, End: null } },
            "A range whose end has no named place did not stay a milestone: " + byLabel[ "B5" ] );
        Assert.True( captured is { Unplaced: 2, EndsLost: 1, UnreadableReferences: [ { Label: "Seite" } ], OtherSchemes: [ { Label: "A1" } ] } && captured.Count( ScanMarkerOutcome.Added ) == 5,
            "The capture did not report the unplaced labels, the lost end, the unread label and the other scheme" );

        var before = book.GetDocumentSource( "marked.xhtml" );
        var ( session, _, status ) = await RevisionMarkersImported( book, definitions, KantB );
        Assert.Equal( string.Join( " ",
            string.Format( CultureInfo.CurrentCulture, ReferenceUiText.SourceCoordinatesPageMarkersImported, 5, 0, 0, 0, 2, 1 ),
            string.Format( CultureInfo.CurrentCulture, ReferenceUiText.SourceCoordinatesRangeEndsNotPlaced, 1 ),
            string.Format( CultureInfo.CurrentCulture, ReferenceUiText.SourceCoordinatesOtherSchemeMarkers, 1, KantA.Id ) ),
            status );
        Assert.True( session.HistoryCount == 2 && session.Project.References.Coordinates.Length == 5 && book.GetDocumentSource( "marked.xhtml" ) == before,
            "The capture was not one step or changed the book" );
        await session.UndoAsync( TestContext.Current.CancellationToken );
        Assert.Empty( session.Project.References.Coordinates );
    }
}
