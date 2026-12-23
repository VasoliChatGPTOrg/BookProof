using System.Security.Cryptography;
using Vipl.BookProof.Core.Localization;
using Vipl.BookProof.References.Localization;
using Xunit;

namespace Vipl.BookProof.References.Tests;

/// <summary>
/// Issue #607 (parent #605, on the #606 model): capture and verification of source coordinates against a scanned edition. The scan is
/// a text layer as PDFium reads it (one string per physical page) with Kant A/B margin markers, OCR misreads, a running head, printed
/// page numbers that skip a plate and a page whose header and footer disagree; the revision is the #606 reference book.
/// </summary>
public sealed partial class ReferenceSuite
{
    private static readonly byte[] CaptureScanBytes = [ 37, 80, 68, 70, 1 ];
    private static readonly byte[] ReplacementScanBytes = [ 37, 80, 68, 70, 2 ];

    private static string ScanIdentity( byte[] bytes ) => Convert.ToHexString( SHA256.HashData( bytes ) );
    /// <summary>
    /// A Meiner scan: page 1 prints 12 and carries A19 and B33 together, page 2 the misread A 34l, page 3 B274, page 4 the ambiguous
    /// B 27S between B274 and B277 on page 5, whose context is not in the revision. Ordinary words after A and B are not markers.
    /// </summary>
    private static readonly PdfTextLayer KantScan = new( [ $"12\nA 19 B 33 {KantBoth} ist die Wissenschaft.\nA lot of words, B is a letter.", $"13\nA 34l {KantFirstOnly} der ersten Auflage.", $"14\nB 274 {KantSecondOnly}, nur in der zweiten.", "15\nB 27S Eine Seite, die die Revision nicht enthält.", "16\nB 277 Noch eine Seite ohne Gegenstück." ] );

    private static ReferenceSystemLibrary CaptureDefinitions() => ReferenceSystems() with
    {
        Coordinates = []
    };
    // Issue #607: "Import ... source markers", "Test OCR misread markers ... parallel A/B pagination", "distinguish observed ... and preserve
    // missing/ambiguous values". Protects that a marker keeps the exact text read, that a misread digit is read as its digit, that a reading
    // with several digits stays uncertain and is ranked by the certain markers around it, and that prose after A or B is not a marker.
    [ Fact( DisplayName = "Scan markers are read with their exact evidence, OCR misreads and ambiguous readings, and ordinary words are not markers" ) ]
    public void ScanMarkerReading()
    {
        var a = ScanMarkerReader.Read( KantScan, KantA, ct: TestContext.Current.CancellationToken );
        var b = ScanMarkerReader.Read( KantScan, KantB, ct: TestContext.Current.CancellationToken );
        Assert.True( a.Mode == ScanMarkerMode.Inline && b.Mode == ScanMarkerMode.Inline );
        Assert.True( a.Markers.Select( marker => ( marker.PdfPage, marker.Evidence, KantA.Format( marker.Label ) ) ).SequenceEqual( [ ( 1, "A 19", "A19" ), ( 2, "A 34l", "A341" ) ] ),
            "The A markers were not read with their evidence: " + string.Join( ", ", a.Markers.Select( marker => marker.Evidence ) ) );
        Assert.True( b.Markers.Select( marker => ( marker.PdfPage, KantB.Format( marker.Label ) ) ).SequenceEqual( [ ( 1, "B33" ), ( 3, "B274" ), ( 4, "B275" ), ( 5, "B277" ) ] ),
            "The B markers were not read, or the ambiguous one was not ranked between its neighbours" );
        var first = a.Markers[ 0 ];
        Assert.True( first is { Certainty: ReferenceCertainty.Observed, PrintedPage: "12", Offset: 3, Alternatives.IsEmpty: true }
            && first.Context.StartsWith( "Die transzendentale Ästhetik", StringComparison.Ordinal ),
            "A marker lost its printed page, offset or context, or the B marker beside it was taken for context: " + first.Context );
        Assert.True( new ReferenceProvenance( ReferenceCertainty.Observed )
        {
            Evidence = a.Markers[ 1 ].Evidence
        }.Misread( KantA, a.Markers[ 1 ].Label )
            && !new ReferenceProvenance( ReferenceCertainty.Observed )
            {
                Evidence = first.Evidence
            }.Misread( KantA, first.Label ),
            "A misread marker is not told apart from a marker read as written" );
        var uncertain = b.Markers[ 2 ];
        Assert.True( uncertain.Evidence == "B 27S"
            && uncertain.Alternatives.SequenceEqual( [ Label( "278" ) ] ), "The other reading of an ambiguous marker was not kept" );
        // Without certain neighbours the readings keep the order of the OCR confusion and stay alternatives.
        var alone = ScanMarkerReader.Read( new( [ "B 2S Text ohne Nachbarn." ] ), KantB, ct: TestContext.Current.CancellationToken ).Markers.Single();
        Assert.True( alone.Label == Label( "25" ) && alone.Alternatives.SequenceEqual( [ Label( "28" ) ] ), "A lone ambiguous marker was decided" );
        Assert.True( ScanMarkerReader.Read( KantScan, Stephanus, ct: TestContext.Current.CancellationToken ) is { Mode: ScanMarkerMode.Unsupported, Markers.IsEmpty: true }, "Unprefixed multi-level labels were guessed from numbers" );
    }

    // Issue #607: "PDF page vs printed label", "nonconsecutive pages", "conflicting labels", "distinguish observed from inferred". Protects that
    // the printed number is read from the first or last line or a running head and kept apart from the physical page, that a page without
    // a number is inferred only when the numbers around it advance exactly with the pages, that a plate gap stays without a label, and that
    // a header and footer that disagree keep both readings.
    [ Fact( DisplayName = "Printed page labels keep the physical page apart, infer only consecutive gaps, keep nonconsecutive gaps and conflicting labels" ) ]
    public void PrintedPageCapture()
    {
        PdfTextLayer scan = new( [ "ii\nVorrede der Herausgeber.", "Einleitung in die Kritik.\n1", "2 Einleitung\nDie reine Vernunft fragt.", "Eine Seite ohne gedruckte Zahl.", "4\nDie Ästhetik beginnt.", "", "Nach der Tafel.\n7", "8\nDie Logik.\n9", "l0\nDie Analytik.", "Fußnoten folgen.\n1 Eine Anmerkung, keine Seitenzahl." ] );
        var reading = ScanMarkerReader.Read( scan, MeinerPages, ct: TestContext.Current.CancellationToken );
        Assert.Equal( ScanMarkerMode.PrintedPage, reading.Mode );
        Assert.True( reading.Markers.Select( marker => ( marker.PdfPage, marker.Label.Values[ 0 ], marker.Certainty ) ).SequenceEqual( [ ( 1, "ii", ReferenceCertainty.Observed ),
            ( 2, "1", ReferenceCertainty.Observed ),
            ( 3, "2", ReferenceCertainty.Observed ),
            ( 4, "3", ReferenceCertainty.Inferred ),
            ( 5, "4", ReferenceCertainty.Observed ),
            ( 7, "7", ReferenceCertainty.Observed ),
            ( 8, "8", ReferenceCertainty.Observed ),
            ( 9, "10", ReferenceCertainty.Observed ) ] ),
            "The printed pages are not the observed, inferred and missing ones: " + string.Join( ", ", reading.Markers.Select( marker => $"{marker.PdfPage}:{marker.Label.Values[ 0 ]}:{marker.Certainty}" ) ) );
        var inferred = reading.Markers[ 3 ];
        Assert.True( inferred is { Evidence: null, PrintedPage: null, Context: "Eine Seite ohne gedruckte Zahl" }, "An inferred label claims evidence that was not read" );
        var conflicting = reading.Markers[ 6 ];
        Assert.True( conflicting is { Evidence: "8 | 9", PrintedPage: "8 | 9" }
            && conflicting.Alternatives.SequenceEqual( [ Label( "9" ) ] ), "A header and footer that print different numbers did not keep both" );
        Assert.True( reading.Markers[ 7 ] is { Evidence: "l0", PrintedPage: "l0" }
            && reading.Markers[ 2 ].Context == "Die reine Vernunft fragt", "A misread page number or a running head was not read" );
    }

    // Issue #607: "Import ... source markers, retain provenance (edition/source, PDF page vs printed label, exact anchor and evidence)",
    // "parallel A/B pagination", "conflicting labels", "source replacement". Protects that a marker is placed only where its context occurs
    // once in a named element, that A and B of one passage share its anchor, that each coordinate states its scan, page, printed page,
    // evidence and edition, that importing again or from a replacement scan adds nothing for a known place, that a different label at an
    // occupied place is reported instead of overwriting it, and that unplaced labels stay unplaced.
    [ Fact( DisplayName = "Imported markers are placed by unique context with provenance; repeats, agreements, conflicts and a replaced scan change nothing" ) ]
    public async Task ReferenceMarkerImport()
    {
        var revision = await ReferenceBook();
        var scan = ScanIdentity( CaptureScanBytes );
        var markers = ScanMarkerReader.Read( KantScan, KantA, ct: TestContext.Current.CancellationToken ).Markers.AddRange( ScanMarkerReader.Read( KantScan, KantB, ct: TestContext.Current.CancellationToken ).Markers );
        var imported = ReferenceCapture.Import( CaptureDefinitions(), revision, markers, scan, "kant-kdrv-meiner", ct: TestContext.Current.CancellationToken );
        // #675, #607. Import outcomes retain their original evidence in scan order.
        Assert.Equal( markers, imported.Markers.Select( result => result.Marker ) );
        imported.Library.Validate();
        Assert.True( imported.Markers.Select( marker => ( marker.Outcome, marker.Placement ) ).SequenceEqual( [ ( ScanMarkerOutcome.Added, ScanMarkerPlacementStatus.Placed ),
            ( ScanMarkerOutcome.Added, ScanMarkerPlacementStatus.Placed ),
            ( ScanMarkerOutcome.Added, ScanMarkerPlacementStatus.Placed ),
            ( ScanMarkerOutcome.Added, ScanMarkerPlacementStatus.Placed ),
            ( ScanMarkerOutcome.Added, ScanMarkerPlacementStatus.NotFound ),
            ( ScanMarkerOutcome.Added, ScanMarkerPlacementStatus.NotFound ) ] ),
            "The markers were not added and placed as their contexts allow: " + string.Join( ", ", imported.Markers.Select( marker => $"{marker.Outcome}/{marker.Placement}" ) ) );
        var coordinates = imported.Library.Coordinates;
        var ( a19, a341, b33 ) = ( coordinates[ 0 ], coordinates[ 1 ], coordinates[ 2 ] );
        Assert.True( a19.Anchor == new CitationAnchor( KantChapter, "k1", KantBoth + " ist die Wissenschaft" )
            && b33.Anchor == a19.Anchor
            && b33.Scheme == KantB.Id, "Parallel A and B markers of one passage do not share its anchor: " + a19.Anchor );
        Assert.True( a19.Provenance == new ReferenceProvenance( ReferenceCertainty.Observed )
        {
            Source = "kant-kdrv-meiner",
            Scan = scan,
            PdfPage = 1,
            PrintedPage = "12",
            Evidence = "A 19"
        }
            && a341 is { Label.Values: [ "341" ], Provenance: { Evidence: "A 34l", PdfPage: 2, PrintedPage: "13" }, Anchor.ElementId: "k2" },
            "A coordinate does not state its edition, scan, physical and printed page and evidence" );
        var states = imported.Library.Resolve( revision );
        Assert.True( states.Count( state => state.Status == ReferenceCoordinateStatus.Resolved ) == 4
            && states[ 4 ] is { Status: ReferenceCoordinateStatus.Unplaced, Uncertain: true }, "The imported coordinates do not resolve, or the ambiguous unplaced marker is not reported as unplaced and uncertain" );
        Assert.True( imported.Library.Find( new( KantB.Id, Label( "278" ) ) ).Single().Id == coordinates[ 4 ].Id, "The other reading of an uncertain marker is not found" );
        // The navigation targets of a coordinate are its quoted text in the revision and its physical scan page.
        Assert.True( CitationAnchors.SourceRange( revision, a341.Anchor!, ct: TestContext.Current.CancellationToken ) is { Path: KantChapter } range
            && revision.GetDocumentSource( KantChapter ).Substring( range.Offset, range.Length ) == a341.Anchor!.Text
            && a341.Provenance!.PdfPage == 2,
            "A captured coordinate cannot be navigated to in the revision and the scan" );
        var again = ReferenceCapture.Import( imported.Library, revision, markers, scan, "kant-kdrv-meiner", ct: TestContext.Current.CancellationToken );
        Assert.True( again.Library == imported.Library
            && again.Count( ScanMarkerOutcome.AlreadyCaptured ) == markers.Length, "Importing the same scan again changed the library" );
        // A replacement scan of the same edition: known places agree, its unplaced markers are new readings, the old evidence stays.
        var replacement = ScanIdentity( ReplacementScanBytes );
        var replaced = ReferenceCapture.Import( imported.Library, revision, markers, replacement, "kant-kdrv-meiner", ct: TestContext.Current.CancellationToken );
        Assert.True( replaced.Count( ScanMarkerOutcome.Confirmed ) == 4
            && replaced.Count( ScanMarkerOutcome.Added ) == 2
            && replaced.Library.Coordinates.Take( 6 ).SequenceEqual( coordinates ), "A replacement scan overwrote or duplicated placed coordinates" );
        Assert.True( a19.Provenance!.ScanOf( replacement ) == ReferenceEvidenceScan.OtherScan
            && a19.Provenance.ScanOf( scan.ToLowerInvariant() ) == ReferenceEvidenceScan.Current
            && replaced.Library.Resolve( revision ).Count( state => state.Duplicate ) == 4,
            "Evidence of a replaced scan is not told apart, or repeated unplaced labels are not reported" );
        // A different label at an occupied place is a conflict for a person to decide; the existing coordinate stays.
        var verified = CaptureDefinitions() with
        {
            Coordinates = [ Coordinate( KantA, Label( "20" ), KantChapter, "k1", KantBoth + " ist die Wissenschaft" )with
            {
                Provenance = new( ReferenceCertainty.Verified )
            }

            ]
        };
        var conflict = ReferenceCapture.Import( verified, revision, [ markers[ 0 ] ], scan, null, ct: TestContext.Current.CancellationToken );
        Assert.True( conflict.Library == verified
            && conflict.Markers.Single() is { Outcome: ScanMarkerOutcome.Conflict } result
            && result.Coordinate == verified.Coordinates[ 0 ].Id, "A conflicting reading overwrote or joined the verified coordinate" );
        // Context that is repeated, outside every named element or too short is reported and not guessed.
        var places = await ChapterBook( ( "p.xhtml", "<p id='x'>Alpha beta gamma delta.</p><p>Epsilon zeta eta theta.</p><p id='y'>Iota kappa lambda.</p><p id='z'>Iota kappa lambda.</p>" ) );
        Assert.True( ScanMarkerPlacements.Place( places, "alpha, beta  gamma", ct: TestContext.Current.CancellationToken ) is { Status: ScanMarkerPlacementStatus.Placed, Anchor: { ElementId: "x", Text: "Alpha beta gamma", Start: 0 } }
            && ScanMarkerPlacements.Place( places, "Iota kappa lambda", ct: TestContext.Current.CancellationToken ).Status == ScanMarkerPlacementStatus.Ambiguous
            && ScanMarkerPlacements.Place( places, "Epsilon zeta eta", ct: TestContext.Current.CancellationToken ).Status == ScanMarkerPlacementStatus.NoElementId
            && ScanMarkerPlacements.Place( places, "Omega psi chi", ct: TestContext.Current.CancellationToken ).Status == ScanMarkerPlacementStatus.NotFound
            && ScanMarkerPlacements.Place( places, "Alpha beta", ct: TestContext.Current.CancellationToken ).Status == ScanMarkerPlacementStatus.TooFewWords,
            "A repeated, unnamed, missing or short context was placed" );
        Refused( () => ReferenceCapture.Import( new(), revision, markers, scan, null, ct: TestContext.Current.CancellationToken ), ReferencesErrors.ReferenceSchemeNotFound );
    }

    // Issue #686 (from #607's open point "placement scans the whole book per marker (slow on very large books)"): "efficient marker
    // indexing". Protects that an import reads the revision once through ScanMarkerIndex and that the index keeps #607's placement rules:
    // the innermost named element whose text holds the words is the place (a named container whose named descendant does not hold them is
    // still a place), words outside every named element are unnamed, a repeat in another document is ambiguous, a document whose text lacks
    // the words is skipped without changing any answer, and the index answers exactly as placing each marker alone.
    [ Fact( DisplayName = "One index of the revision places many markers in the innermost named elements, across documents, as placing each alone does" ) ]
    public async Task ScanMarkerIndexPlacement()
    {
        var book = await ChapterBook( ( "one.xhtml", "<section id='s'><p id='inner'>Nested words only here.</p><p>Section words without paragraph id.</p>" + "<div id='d'><span id='e'>Split</span> words across elements.</div></section>" ), ( "two.xhtml", "<p id='t'>Twice written words appear.</p><p>Loose words outside names.</p>" ), ( "three.xhtml", "<p id='u'>Twice written words appear.</p><p id='v'>Nothing that matters.</p>" ) );
        ScanMarkerIndex index = new( book );
        ( string Context, ScanMarkerPlacement Expected )[] cases = [ ( "nested words only", new( ScanMarkerPlacementStatus.Placed, new( "one.xhtml", "inner", "Nested words only" ) ) ),
            ( "Section words without", new( ScanMarkerPlacementStatus.Placed, new( "one.xhtml", "s", "Section words without", 23 ) ) ),
            ( "split words across", new( ScanMarkerPlacementStatus.Placed, new( "one.xhtml", "d", "Split words across" ) ) ),
            ( "loose words outside", new( ScanMarkerPlacementStatus.NoElementId ) ),
            ( "twice written words", new( ScanMarkerPlacementStatus.Ambiguous ) ),
            ( "no such words", new( ScanMarkerPlacementStatus.NotFound ) ),
            ( "too short", new( ScanMarkerPlacementStatus.TooFewWords ) ) ];
        foreach ( var ( context, expected ) in cases )
        {
            var indexed = index.Place( context, ct: TestContext.Current.CancellationToken );
            Assert.True( indexed == expected
                && ScanMarkerPlacements.Place( book, context, ct: TestContext.Current.CancellationToken ) == indexed,
                $"The index placed \"{context}\" as {indexed.Status} {indexed.Anchor}, not as {expected.Status} {expected.Anchor}" );
        }

        using CancellationTokenSource cancelled = new();
        await cancelled.CancelAsync();
        Assert.Throws<OperationCanceledException>( () => new ScanMarkerIndex( book, cancelled.Token ) );
        Assert.Throws<OperationCanceledException>( () => index.Place( "nested words only", cancelled.Token ) );
    }

    // Issue #607: "explicit verification and correction workflow", "Keep source scan read-only; canonical edit transactions atomic/undoable",
    // "manually assign source markers". Protects that an import of many markers is one Undo step, that verifying keeps the evidence and
    // dismisses alternatives only on request, that a correction keeps the misread evidence, that an unwritable label is refused, that a
    // manual label is verified without evidence, and that the scan bytes and a pending draft are untouched.
    [ Fact( DisplayName = "Import, verification, correction and manual assignment are single Undo steps that keep the scan bytes and drafts" ) ]
    public async Task ReferenceCaptureEditing()
    {
        var ( session, bible, draft ) = await DraftedReferenceSession( [ .. CaptureScanBytes ] );
        var project = session.Project;
        session.ChangeReferences( project.References, CaptureDefinitions() );
        var definitions = project.References;
        var scan = ScanIdentity( CaptureScanBytes );
        var markers = ScanMarkerReader.Read( KantScan, KantB, ct: TestContext.Current.CancellationToken ).Markers;
        session.ChangeReferences( definitions, ReferenceCapture.Import( definitions, project.After!, markers, scan, "kant-kdrv-meiner", ct: TestContext.Current.CancellationToken ).Library );
        Assert.True( session.HistoryCount == 2 && project.References.Coordinates.Length == 4, "An import of several markers was not one step" );
        var imported = project.References;
        var uncertain = imported.Coordinates[ 2 ];
        session.ChangeReferences( imported, ReferenceCapture.Verify( imported, uncertain.Id ) );
        var afterVerification = project.References;
        var verified = afterVerification.Coordinates[ 2 ];
        Assert.True( verified is { Label.Values: [ "275" ], Alternatives.IsEmpty: true, Provenance: { Certainty: ReferenceCertainty.Verified, Evidence: "B 27S", PdfPage: 4 } }, "Verification did not confirm the label while keeping its evidence" );
        Assert.True( verified.Provenance!.Misread( KantB, verified.Label ), "A verified misread no longer states that it was misread" );
        var before = project.References;
        Refused( () => ReferenceCapture.Correct( before, verified.Id, Label( "x" ) ), ReferencesErrors.ReferenceLabelNotInScheme );
        session.ChangeReferences( before, ReferenceCapture.Correct( before, verified.Id, Label( "278" ) ) );
        Assert.True( project.References.Coordinates[ 2 ] is { Label.Values: [ "278" ], Provenance: { Certainty: ReferenceCertainty.Verified, Evidence: "B 27S" } }, "A correction lost the evidence that was read" );
        var ( assigned, id ) = ReferenceCapture.Assign( project.References, KantB.Id, Label( "276" ), null, scan, 5, "kant-kdrv-meiner" );
        session.ChangeReferences( project.References, assigned );
        Assert.True( project.References.Coordinates.Single( coordinate => coordinate.Id == id ).Provenance == new ReferenceProvenance( ReferenceCertainty.Verified )
        {
            Source = "kant-kdrv-meiner",
            Scan = scan,
            PdfPage = 5
        },
            "A manual label is not a verified label of its scan page without evidence" );
        Refused( () => ReferenceCapture.Assign( project.References, "unknown", Label( "1" ), null, null, null, null ), ReferencesErrors.ReferenceSchemeNotFound );
        Assert.True( session.HistoryCount == 5
            && project.PdfContent.SequenceEqual( CaptureScanBytes )
            && bible is { Modified: true }
            && bible.Draft == draft, "Capture changed the scan bytes or the draft, or did not record one step per operation" );
        foreach ( var expected in new[] { afterVerification, definitions } )
        {
            await session.UndoAsync( ct: TestContext.Current.CancellationToken );
            await session.UndoAsync( ct: TestContext.Current.CancellationToken );
            Assert.Equal( expected, project.References );
        }
        Assert.Equal( draft, bible.Draft );
        await session.RedoAsync( ct: TestContext.Current.CancellationToken );
        Assert.True( project.References == imported, "Redo did not restore the import" );
        var ( scheme, schemeId ) = ReferenceCapture.DefineScanScheme( CaptureDefinitions(), "Meiner Seiten", "", "Kritik", "meiner.pdf" );
        Assert.True( scheme.FindScheme( schemeId ) is { Source: { } source, Levels: [ { Kind: ReferenceLevelKind.Text } ] }
            && scheme.Sources.Single( entry => entry.Id == source ).Title == "meiner.pdf"
            && ReferenceCapture.DefineScanScheme( scheme, "Kant A", "A", "", "meiner.pdf" ) is { Library: var both }
            && both.Sources.Length == scheme.Sources.Length,
            "Defining a scan scheme did not reuse the work and the scan's source" );
        Refused( () => ReferenceCapture.DefineScanScheme( scheme, " ", "A", "", "meiner.pdf" ), ReferencesErrors.ReferenceSchemeNotDefinable );
    }

    // Issue #607: "persistence", with the AGENTS.md rule that a format change raises the version and reads the previous one. Protects that
    // provenance is written in version 2 and reopens unchanged byte for byte, that a version 1 entry of #606 opens as version 2 with its
    // coordinates and no provenance, that a version 1 entry cannot smuggle provenance, and that malformed provenance is refused.
    // #609 raised the format to version 3 (sides and correspondences): the entry is now checked in the current version, the version 1
    // fixtures are rewritten without the version 3 members (EarlierReferenceEntry), and the newer refused version is the one after the
    // current one. What each check protects is unchanged.
    [ Fact( DisplayName = "Provenance survives save and reopen, version 1 entries migrate, and invalid provenance is refused" ) ]
    public async Task ReferenceProvenancePersistence()
    {
        var project = new ReviewProject
        {
            After = await ReferenceBook()
        };
        var session = new EditingSession( project );
        var scan = ScanIdentity( CaptureScanBytes );
        var definitions = ReferenceSystems();
        var library = ReferenceCapture.Import( CaptureDefinitions(), project.After!, ScanMarkerReader.Read( KantScan, KantA, ct: TestContext.Current.CancellationToken ).Markers, scan, "kant-kdrv-meiner", ct: TestContext.Current.CancellationToken ).Library;
        var directory = Directory.CreateTempSubdirectory( "bookproof-provenance-" ).FullName;
        try
        {
            var json = await DeterministicReferenceEntry( session, directory, library );
            Assert.True( json.Contains( "\"certainty\": \"Observed\"", StringComparison.Ordinal )
                && json.Contains( "\"evidence\": \"A 34l\"", StringComparison.Ordinal ), "Provenance was not written" );
            // A #606 project: the same entry without provenance, stating version 1.
            var legacy = Path.Combine( directory, "legacy" + ReviewProject.FileExtension );
            session.ChangeReferences( project.References, definitions );
            await project.SaveAsync( legacy, cancellationToken: TestContext.Current.CancellationToken );
            var version1 = EarlierReferenceEntry( await ReadReferenceEntry( legacy ), ReferenceSystemLibrary.FirstVersion );
            await WriteReferenceEntry( legacy, version1 );
            var migrated = await ReviewProject.LoadAsync( legacy, cancellationToken: TestContext.Current.CancellationToken );
            Assert.True( migrated.References == definitions
                && migrated.References.SchemaVersion == ReferenceSystemLibrary.CurrentVersion
                && migrated.References.Coordinates.All( coordinate => coordinate.Provenance is null ), "A version 1 entry did not migrate unchanged" );
            var resaved = Path.Combine( directory, "resaved" + ReviewProject.FileExtension );
            await migrated.SaveAsync( resaved, cancellationToken: TestContext.Current.CancellationToken );
            Assert.True( ( await ReadReferenceEntry( resaved ) ).Contains( $"\"schemaVersion\": {ReferenceSystemLibrary.CurrentVersion}", StringComparison.Ordinal ), "A migrated entry was not written in the current version" );
            ( string Json, string Expected )[] refused = [ ( EarlierReferenceEntry( json, ReferenceSystemLibrary.FirstVersion ), ReferencesErrors.InvalidReferenceSystems ),
                ( json.Replace( $"\"schemaVersion\": {ReferenceSystemLibrary.CurrentVersion}", $"\"schemaVersion\": {ReferenceSystemLibrary.CurrentVersion + 1}", StringComparison.Ordinal ), ErrorText.Format( ReferencesErrors.UnsupportedReferenceSystemsVersion, ReferenceSystemLibrary.CurrentVersion + 1, ReferenceSystemLibrary.CurrentVersion ) ),
                ( json.Replace( "\"certainty\": \"Observed\"", "\"certainty\": \"Guessed\"", StringComparison.Ordinal ), ErrorText.Format( ReferencesErrors.MalformedReferenceSystems, "$" ) ) ];
            await RefusedReferenceEntries( legacy, json, refused );
        }
        finally
        {
            Directory.Delete( directory, true );
        }

        var observed = library.Coordinates[ 0 ];
        ReferenceProvenance[] invalid = [ observed.Provenance!with
        {
            Source = "unknown"
        },
            observed.Provenance!with
        {
            Scan = null
        },
            observed.Provenance!with
        {
            Scan = "not a hash"
        },
            observed.Provenance!with
        {
            PdfPage = 0
        },
            observed.Provenance!with
        {
            Certainty = ReferenceCertainty.Inferred
        },
            observed.Provenance!with
        {
            Evidence = " "
        }

        ];
        foreach ( var provenance in invalid )
        {
            try
            {
                ( library with
                {
                    Coordinates = library.Coordinates.SetItem( 0, observed with
                    {
                        Provenance = provenance
                    } )
                }

                ).Validate();
                Assert.Fail( "Invalid provenance was accepted: " + provenance );
            }
            catch ( InvalidDataException )
            {
            }
        }
    }
}
