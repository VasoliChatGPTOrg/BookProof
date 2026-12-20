using Vipl.BookProof.References.Localization;
using Xunit;

namespace Vipl.BookProof.References.Tests;

/// <summary>
/// Issue #686 ("Implement scan rectangle evidence"; docs/design/reference-coordinates.md, "Scan rectangle evidence (#686)"): a label read
/// by OCR records the rectangle of the page image where its exact text stands, as fractions of the page, from the boxes of its words. It is
/// recorded only where that text stands at one place, kept in the label's provenance from version 5 of the reference systems entry, and
/// given to the scan view when the label is shown. A page with a text layer of its own has no word boxes: its labels record the rectangle
/// the scan's reader measures for their text (the follow-up of the same section, "labels read from a text layer"), under the same rule
/// of one place, and none where no reader is given.
/// </summary>
public sealed partial class ReferenceSuite
{
    /// <summary>The rectangle of "A 19" in <see cref="LaidOut"/> of the Kant scan's first page: the first two words of its second line.</summary>
    private static readonly ReferenceScanRegion KantA19Region = new( 0.1, 0.2, 0.035, 0.05 );

    /// <summary>
    /// A page whose words stand in a grid: the word at index i of line l has its box at 0.1 + 0.02 i from the left and 0.1 + 0.1 l from
    /// the top, 0.015 wide and 0.05 high.
    /// </summary>
    private static OcrPage LaidOut( string text ) => new( text,
        [
            .. text.Split( '\n' ).SelectMany( ( line, row ) => line.Split( ' ' ).Select( ( word, column ) => new OcrWord( word, 0.1 + 0.02 * column, 0.1 + 0.1 * row, 0.015, 0.05, null ) ) )
    ] );

    // The rectangle joins the boxes of the words the evidence stands in and is a fraction of the page whatever the image size. Evidence
    // that is only part of a longer number, that is not on the page or that stands at two places gets no rectangle: none is guessed.
    // Only markers of pages OCR read are located, and an inferred marker has no evidence to locate.
    [ Fact( DisplayName = "A marker read by OCR gets the rectangle of its words only where its exact text stands at one place" ) ]
    public void OcrMarkerRegion()
    {
        var page = HocrReader.Read( HocrPage )!;
        Assert.Equal( new( 0.1, 0.1, 0.12, 0.02 ), ScanMarkerRegions.Of( page, "A 19" ) );
        Assert.Equal( new( 0.1, 0.05, 0.06, 0.02 ), ScanMarkerRegions.Of( page, "12" ) );
        Assert.All( new[] { "A 1", "9", "Kant", "" }, evidence => Assert.Null( ScanMarkerRegions.Of( page, evidence ) ) );
        Assert.Null( ScanMarkerRegions.Of( LaidOut( "12 A 19\nB 33 12" ), "12" ) );

        ScanMarker read = new( KantA.Id, 1, Label( "19" ), ReferenceCertainty.Observed )
        {
            Evidence = "A 19"
        };
        var located = ScanMarkerRegions.Locate( [ read,
            read with
                {
                    PdfPage = 2
                },
            new( KantA.Id, 1, Label( "20" ), ReferenceCertainty.Inferred ),
            read with
                {
                    PdfPage = 3
                } ],
            [ LaidOut( KantScan.Pages[ 0 ] ), null ] );
        Assert.Equal( [ KantA19Region, null, null, null ], located.Select( marker => marker.Region ) );
        Assert.Equal( [ read.Label, read.Label, Label( "20" ), read.Label ], located.Select( marker => marker.Label ) );
    }

    // Import keeps the rectangle in the provenance of the label OCR read, states it in the label's row and gives it to the scan view with
    // the page when the label is shown; labels of pages with their own text layer have none, and importing again adds nothing.
    [ Fact( DisplayName = "Scan import records the rectangle of a label read by OCR and shows the label's page with it" ) ]
    public async Task OcrImportRecordsRegion()
    {
        var ct = TestContext.Current.CancellationToken;
        var ( session, workbench ) = await OcrWorkbench( new( [ "", .. KantScan.Pages[ 1 .. ] ] ), KantFirstPageOcr( laidOut: true ) );
        await workbench.ImportAsync( KantA.Id, ct: ct );
        var read = Assert.Single( session.Project.References.Coordinates, coordinate => coordinate.Provenance is { PdfPage: 1 } );
        Assert.Equal( KantA19Region, read.Provenance!.Region );
        Assert.All( session.Project.References.Coordinates.Where( coordinate => coordinate.Id != read.Id ), coordinate => Assert.Null( coordinate.Provenance?.Region ) );
        Assert.All( workbench.Rows( KantA.Id ),
            row => Assert.Equal( row.State.Coordinate.Id == read.Id, row.Text.Contains( ReferenceUiText.SourceCoordinatesRegion, StringComparison.Ordinal ) ) );

        Assert.Equal( ( 1, KantA19Region ), await ShownOnScan( session, workbench, read.Id ) );

        var imported = session.Project.References.Coordinates;
        await workbench.ImportAsync( KantA.Id, ct: ct );
        Assert.Equal( imported, session.Project.References.Coordinates );
    }

    /// <summary>The scan page and the rectangle the workbench gives its host when the label is shown.</summary>
    private static async Task<( int Page, ReferenceScanRegion? Region )> ShownOnScan( EditingSession session, SourceCoordinateWorkbench workbench, Guid label )
    {
        ( int Page, ReferenceScanRegion? Region ) shown = default;
        await workbench.ShowAsync( label,
            () => session,
            ( page, region ) =>
        {
            shown = ( page, region );
            return Task.CompletedTask;
        },
            ( _, _, _ ) => Task.FromResult( true ) );
        return shown;
    }

    /// <summary>A reader of the scan's own text that notes the runs it is asked for and answers each with <paramref name="answer"/>.</summary>
    private static ScanTextMeasure Measuring( List<( int Page, int Start, string Text )> asked, Func<( int Page, int Start, string Text ), ReferenceScanRegion?> answer ) => ( runs, _ ) =>
    {
        asked.AddRange( runs );
        return Task.FromResult<ImmutableArray<ReferenceScanRegion?>>( [ .. runs.Select( answer ) ] );
    };

    // #686 (reference-coordinates.md, "Scan rectangle evidence (#686)", labels read from a text layer). Only a marker without a rectangle
    // whose exact text stands at one place of its page's own text is given to the reader, as the page, the start and the text of that
    // run; the answer is kept to the stored decimals. A text that is repeated, missing or only part of a longer number, a page without
    // text or beyond the scan, a marker without evidence and one OCR already located are not asked about, and an answer that is empty,
    // absent or not one rectangle for each run records nothing: none is guessed.
    [ Fact( DisplayName = "A marker read from a text layer gets the rectangle the scan's reader measures only where its exact text stands at one place" ) ]
    public async Task TextLayerMarkerRegion()
    {
        var ct = TestContext.Current.CancellationToken;
        PdfTextLayer text = new( [ "12\nA 19 B 33 Die Logik.", "A 20 steht hier, A 20 auch.", "13\nA 21 und A 215.", "" ] );
        ScanMarker read = new( KantA.Id, 1, Label( "19" ), ReferenceCertainty.Observed )
        {
            Evidence = "A 19"
        };
        ImmutableArray<ScanMarker> markers = [ read,
            OnPage( 2, "A 20" ),
            OnPage( 3, "A 21" ),
            OnPage( 3, "A 22" ),
            OnPage( 3, "A 2" ),
            OnPage( 4, "A 19" ),
            OnPage( 5, "A 19" ),
            new( KantA.Id, 1, Label( "20" ), ReferenceCertainty.Inferred ),
            read with
                {
                    Region = KantA19Region
                } ];

        List<( int Page, int Start, string Text )> asked = [];
        var located = await ScanMarkerRegions.LocateInTextAsync( markers,
            text,
            Measuring( asked, run => run.Page == 1 ? new( 0.12345678, 0.2, 0.3000049, 0.05 ) : new( 0.5, 0.5, 0, 0.1 ) ),
            ct );
        Assert.Equal( [ ( 1, 3, "A 19" ), ( 3, 3, "A 21" ) ], asked );
        Assert.Equal( [ new( 0.1235, 0.2, 0.3, 0.05 ), null, null, null, null, null, null, null, KantA19Region ], located.Select( marker => marker.Region ) );
        Assert.Equal( markers.Select( marker => ( marker.PdfPage, marker.Label, marker.Evidence ) ),
            located.Select( marker => ( marker.PdfPage, marker.Label, marker.Evidence ) ) );

        Assert.Equal( markers, await ScanMarkerRegions.LocateInTextAsync( markers, text, Measuring( [], _ => null ), ct ) );
        Assert.Equal( markers, await ScanMarkerRegions.LocateInTextAsync( markers, text, ( _, _ ) => Task.FromResult<ImmutableArray<ReferenceScanRegion?>>( [ KantA19Region ] ), ct ) );
        return;

        ScanMarker OnPage( int page, string evidence ) => read with
        {
            PdfPage = page,
            Evidence = evidence
        };
    }

    // #686 (the same section). Import asks the scan's reader only about the label of a page with text of its own and keeps its answer in
    // that label's provenance, beside the rectangle OCR's word boxes give the label of the page OCR read; both rows state the rectangle,
    // the label is shown with it on its scan page, and importing again adds nothing.
    [ Fact( DisplayName = "Scan import records the rectangle of a label read from the scan's own text layer beside the one OCR read" ) ]
    public async Task TextLayerImportRecordsRegion()
    {
        var ct = TestContext.Current.CancellationToken;
        ReferenceScanRegion measured = new( 0.25, 0.125, 0.05, 0.02 );
        List<( int Page, int Start, string Text )> asked = [];
        var ( session, workbench ) = await OcrWorkbench( new( [ "", .. KantScan.Pages[ 1 .. ] ] ), KantFirstPageOcr( laidOut: true ), Measuring( asked, _ => measured ) );
        await workbench.ImportAsync( KantA.Id, ct: ct );

        Assert.Equal( [ ( 2, 3, "A 34l" ) ], asked );
        var imported = session.Project.References.Coordinates;
        Assert.Equal( [ ( 1, KantA19Region ), ( 2, measured ) ],
            imported
                .OrderBy( coordinate => coordinate.Provenance!.PdfPage )
                .Select( coordinate => ( coordinate.Provenance!.PdfPage, coordinate.Provenance.Region ) ) );
        Assert.All( workbench.Rows( KantA.Id ), row => Assert.Contains( ReferenceUiText.SourceCoordinatesRegion, row.Text, StringComparison.Ordinal ) );

        Assert.Equal( ( 2, measured ), await ShownOnScan( session, workbench, imported.Single( coordinate => coordinate.Provenance is { PdfPage: 2 } ).Id ) );

        await workbench.ImportAsync( KantA.Id, ct: ct );
        Assert.Equal( imported, session.Project.References.Coordinates );
    }

    // Persistence (reference-coordinates.md "Persistence": a format change raises the version and reads the previous ones): version 5
    // writes the rectangle and reopens it, a version 4 entry without rectangles migrates unchanged, and a version 4 entry that states
    // one, a rectangle that is empty or reaches outside the page, and one without its physical page are refused instead of adopted.
    [ Fact( DisplayName = "A scan rectangle survives save and reopen in version 5, version 4 migrates, and an earlier or malformed rectangle is refused" ) ]
    public async Task ScanRegionPersistence()
    {
        var directory = Directory.CreateTempSubdirectory( "bookproof-scan-region-" ).FullName;
        try
        {
            var plain = LocatorSystems();
            var library = plain with
            {
                Coordinates = plain.Coordinates.SetItem( 0,
                    plain.Coordinates[ 0 ] with
                    {
                        Provenance = plain.Coordinates[ 0 ].Provenance! with
                        {
                            Region = KantA19Region
                        }
                    } )
            };
            var ( session, path, json ) = await SavedLocatorEntry( library, directory, "region" );
            Assert.Contains( "\"schemaVersion\": 5,", json, StringComparison.Ordinal );
            Assert.True( json.ReplaceLineEndings( "\n" ).Contains(
                "\"region\": {\n          \"left\": 0.1,\n          \"top\": 0.2,\n          \"width\": 0.035,\n          \"height\": 0.05\n        }", StringComparison.Ordinal ),
                "The rectangle was not written as the four fractions of version 5" );
            await EarlierEntryMigrates( session, directory, plain, ReferenceSystemLibrary.IdentifierVersion );

            await RefusedReferenceEntries( path,
                json,
                new[]
                {
                    EntryOfVersion( json, ReferenceSystemLibrary.IdentifierVersion ),
                    json.Replace( "\"width\": 0.035", "\"width\": 0", StringComparison.Ordinal ),
                    json.Replace( "\"left\": 0.1", "\"left\": 0.99", StringComparison.Ordinal ),
                    json.Replace( "\"pdfPage\": 3,", "", StringComparison.Ordinal )
                }.Select( damaged => ( damaged, ReferencesErrors.InvalidReferenceSystems ) ) );
        }
        finally
        {
            Directory.Delete( directory, true );
        }
    }

    /// <summary>
    /// Saves the session's project with <paramref name="plain"/>, which states no member later than <paramref name="version"/>, restates
    /// the saved entry as that version and checks that it loads unchanged as the current version. Shared by the #686 persistence checks
    /// of source identifiers (version 3 to 4) and scan rectangles (version 4 to 5).
    /// </summary>
    private static async Task EarlierEntryMigrates( EditingSession session, string directory, ReferenceSystemLibrary plain, int version )
    {
        session.ChangeReferences( session.Project.References, plain );
        var ( legacy, _ ) = await SavedAndReopened( session.Project, directory, "legacy", plain );
        await WriteReferenceEntry( legacy, EntryOfVersion( await ReadReferenceEntry( legacy ), version ) );
        var migrated = await ReferenceProject.LoadAsync( legacy, cancellationToken: TestContext.Current.CancellationToken );
        Assert.True( migrated.References == plain && migrated.References.SchemaVersion == ReferenceSystemLibrary.CurrentVersion, $"A version {version} entry did not migrate unchanged" );
    }

    /// <summary>A reference systems entry of the current version restated as <paramref name="version"/>, with its members as they are.</summary>
    private static string EntryOfVersion( string json, int version ) =>
        json.Replace( $"\"schemaVersion\": {ReferenceSystemLibrary.CurrentVersion}", $"\"schemaVersion\": {version}", StringComparison.Ordinal );
}
