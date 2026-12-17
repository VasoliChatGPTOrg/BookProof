using Vipl.BookProof.References.Localization;
using System.Globalization;
using System.Text.RegularExpressions;
using Vipl.BookProof.Core.Localization;
using Vipl.BookProof.EpubNavigation;
using Xunit;

namespace Vipl.BookProof.References.Tests;

/// <summary>
/// Issue #608 (parent #605): navigate and export canonical locators independently of print pagination. The fixture is two Kant
/// chapters with parallel A/B coordinates, an A-only paragraph after a B range with an explicit end, an uncertain B label, a duplicate
/// A label, an unplaced B label and a printed page of a modern edition, plus a Stephanus range in a Greek chapter, all over the
/// #606 model fixtures (KantA, KantB, MeinerPages, Stephanus).
/// </summary>
public sealed partial class ReferenceSuite
{
    // #608. Each canonical export is inspected after loading the resulting EPUB, including explicit range ends.
    private static async Task<( ReferenceExportResult Export, ImmutableArray<ExportedReference> Markers )> ExportStephanusAsync( Book revision, ReferenceSystemLibrary library )
    {
        var canonical = await ReferenceExport.ExportAsync( revision, library, Stephanus.Id, pageList: true, ct: TestContext.Current.CancellationToken );
        var reopened = await Book.LoadBytesAsync( "s.epub", canonical.Bytes, ct: TestContext.Current.CancellationToken );
        return ( canonical, ReferenceExport.Read( reopened ) );
    }

    private const string LocatorChapterOne = "kant-1.xhtml";
    private const string LocatorChapterTwo = "kant-2.xhtml";
    private const string LocatorGreek = "stephanus.xhtml";
    private const string LocatorNavigation = "nav.xhtml";
    private const string PrivateNote = "Private reader note: compare with the Academy edition";
    private const string PrivateEvidence = "A 5l";
    private const string PrivateScan = "0f1e2d3c4b5a69788796a5b4c3d2e1f00f1e2d3c4b5a69788796a5b4c3d2e1f0";

    private static string LocatorChapter( string body ) => "<?xml version='1.0' encoding='utf-8'?>\n<html xmlns='http://www.w3.org/1999/xhtml' " + $"xmlns:epub='http://www.idpf.org/2007/ops'><head><title>Kapitel</title></head><body>\n{body}\n</body></html>";
    /// <summary>The locator fixture; <paramref name="pageMarker"/> adds a page-break marker of the printed edition to the second chapter.</summary>
    private static Task<Book> LocatorBook( string pageMarker = "" ) => SpineBook( "locators.epub",
        [ ( LocatorChapterOne, LocatorChapter( "<h1 id='h'>Transzendentale Ästhetik</h1>\n<p id='a'>Erster Absatz über Raum.</p>\n" + "<p id='b'>Zweiter Absatz über Zeit.</p>\n<p id='c'>Dritter Absatz nur in A.</p>" ) ),
            ( LocatorChapterTwo, LocatorChapter( $"<p id='d'>{pageMarker}Vierter Absatz der zweiten Auflage.</p>\n" + "<p id='e'>Fünfter Absatz mit &amp; Zeichen und <em>Betonung</em>.</p>" ) ),
            ( LocatorGreek, LocatorChapter( $"<p id='s514'>{PlatoStart}{PlatoMiddle}{PlatoEnd}</p>" ) ) ],
        ( LocatorNavigation, LocatorChapter( $"<nav epub:type='toc'><ol><li><a href='{LocatorChapterOne}'>Kant</a></li></ol></nav>" ), "nav" ) );

    private static ReferenceSystemLibrary LocatorSystems() => new()
    {
        Works = [ new( "kant-kdrv", "Kritik der reinen Vernunft" ), new( "plato-republic", "Πολιτεία" ) ],
        Sources = [ new( "kant-kdrv-1781", "kant-kdrv", "Erste Auflage" ), new( "kant-kdrv-1787", "kant-kdrv", "Zweite Auflage" ), new( "kant-kdrv-meiner", "kant-kdrv", "Meiner" )
        {
            Record = new( "zotero", "user:1", "MEINER98" )
        }

        ],
        Schemes = [ KantA, KantB, MeinerPages, Stephanus ],
        Coordinates = [ Coordinate( KantA, Label( "19" ), LocatorChapterOne, "a", "Erster Absatz" )with
        {
            Provenance = new( ReferenceCertainty.Observed )
            {
                Source = "kant-kdrv-1781",
                Scan = PrivateScan,
                PdfPage = 3,
                Evidence = PrivateEvidence
            }
        },
            Coordinate( KantB, Label( "33" ), LocatorChapterOne, "a", "Erster Absatz" ),
            Coordinate( MeinerPages, Label( "93" ), LocatorChapterOne, "a", "Erster Absatz" ),
            Coordinate( KantA, Label( "20" ), LocatorChapterOne, "b", "Zweiter Absatz" ),
            Coordinate( KantB, Label( "34" ), LocatorChapterOne, "b", "Zweiter Absatz" )with
        {
            End = new( LocatorChapterOne, "b", "über Zeit.", 15 )
        },
            Coordinate( KantA, Label( "21" ), LocatorChapterOne, "c", "Dritter Absatz" ),
            Coordinate( KantA, Label( "51" ), LocatorChapterTwo, "d", "Vierter Absatz" ),
            Coordinate( KantB, Label( "75" ), LocatorChapterTwo, "d", "Vierter Absatz" ),
            Coordinate( KantA, Label( "52" ), LocatorChapterTwo, "e", "Fünfter Absatz" ),
            Coordinate( KantB, Label( "76" ), LocatorChapterTwo, "e", "Fünfter Absatz" )with
        {
            Alternatives = [ Label( "78" ) ]
        },
            Coordinate( KantA, Label( "53" ), LocatorChapterTwo, "e", "Zeichen", 21 ),
            new( Guid.NewGuid(), KantA.Id, Label( "53" ) ),
            new( Guid.NewGuid(), KantB.Id, Label( "275" ) ),
            Coordinate( Stephanus, Label( "514", "a" ), LocatorGreek, "s514", PlatoStart )with
        {
            End = new( LocatorGreek, "s514", PlatoEnd, PlatoEndOffset )
        }

        ]
    };
    // #659, #608: caret labels are for the committed revision only. Cached labels must not survive a change of reference data.
    [ Fact( DisplayName = "Position labels respect edited references, Undo, drafts and cancellation on a warm map" ) ]
    public async Task ReferencePositionLabels()
    {
        var session = await ComparedSession();
        var buffer = session.Open( BookSide.Revision, KantFirst );
        var offset = OffsetOf( buffer.Draft, "Die transzendentale" );
        var status = new ReferencePositionStatus();
        var library = session.Project.References;
        string[] both = [ "A19", "B33" ];
        Assert.True( ( await status.LabelsAsync( session, KantFirst, offset, ct: TestContext.Current.CancellationToken ) ).SequenceEqual( both ) );
        Assert.True( status.LabelsAsync( session, KantFirst, offset, new CancellationToken( true ) ).IsCanceled );
        Assert.True( ( await status.LabelsAsync( session, KantSecond, offset, ct: TestContext.Current.CancellationToken ) ).IsEmpty );
        session.ChangeReferences( library, library with
        {
            Coordinates = [ .. library.Coordinates.Where( coordinate => coordinate.Scheme != KantB.Id ) ]
        } );
        Assert.True( ( await status.LabelsAsync( session, KantFirst, offset, ct: TestContext.Current.CancellationToken ) ).SequenceEqual( [ "A19" ] ) );
        await session.UndoAsync( ct: TestContext.Current.CancellationToken );
        Assert.True( ( await status.LabelsAsync( session, KantFirst, offset, ct: TestContext.Current.CancellationToken ) ).SequenceEqual( both ) );
        session.UpdateDraft( buffer, buffer.Draft + "<" );
        Assert.True( ( await status.LabelsAsync( session, KantFirst, offset, ct: TestContext.Current.CancellationToken ) ).IsEmpty );
        session.UpdateDraft( buffer, buffer.Baseline );
        Assert.True( ( await status.LabelsAsync( session, KantFirst, offset, ct: TestContext.Current.CancellationToken ) ).SequenceEqual( both ) );
    }

    // #659, #608: a requested scheme appears once, in request order. A scheme for another chapter still has no coverage.
    [ Fact( DisplayName = "A multi-scheme quotation shares anchor resolution without mixing order or coverage" ) ]
    public async Task QuotationSchemeOrder()
    {
        var book = await LocatorBook();
        var library = LocatorSystems();
        var source = book.GetDocumentSource( LocatorChapterOne );
        const string text = "Erster Absatz";
        var start = OffsetOf( source, text );
        string[] requested = [ KantB.Id, Stephanus.Id, MeinerPages.Id, KantB.Id, KantA.Id ];
        var quote = ReferenceNavigation.Quote( book, library, requested, LocatorChapterOne, source, start, start + text.Length, ct: TestContext.Current.CancellationToken );
        Assert.True( quote.Text == text );
        Assert.True( quote.Citations.Select( citation => citation.Text ).SequenceEqual( [ "B33", "93", "A19" ] ) );
        Assert.True( quote.Uncovered.SequenceEqual( [ Stephanus ] ) );
    }

    // #608 and #659: report counts, unresolved positions and page-list decisions in the same
    // language as the rest of References, without requiring a desktop or an installed provider.
    [ Fact( DisplayName = "Reference export summaries explain omissions and page list outcomes in the selected language" ) ]
    public void ReferenceExportSummary()
    {
        var library = LocatorSystems();
        var previous = CultureInfo.CurrentUICulture;
        try
        {
            foreach ( var language in new[] { "en", "sr-Latn", "sr-Cyrl" }

            )
            {
                CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo( language );
                ReferenceExportReport report = new( KantA.Id, 4, 0, 2, 1, 3, ReferencePageListOutcome.ExistingPagination );
                var done = string.Format( CultureInfo.CurrentCulture, ReferenceUiText.ReferenceExportDone, 4, KantA.Name, 0 );
                var omissions = string.Format( CultureInfo.CurrentCulture, ReferenceUiText.ReferenceExportLeftOut, 2, 1, 3 );
                Assert.True( report.Describe( library ) == string.Join( " ", done, omissions, ReferenceUiText.ReferenceExportExistingPagination ) );
                ReferenceExportReport plain = new( KantA.Id, 4, 0, 0, 0, 0, ReferencePageListOutcome.NotRequested );
                Assert.True( plain.Describe( library ) == done );
                var canonical = plain with
                {
                    PageList = ReferencePageListOutcome.NotAPagination
                };
                Assert.True( canonical.Describe( library ) == done + " " + string.Format( CultureInfo.CurrentCulture, ReferenceUiText.ReferenceExportCanonical, KantA.Name ) );
            }
        }
        finally
        {
            CultureInfo.CurrentUICulture = previous;
        }
    }

    // #608 and #659: the next distinct start ends every milestone at a shared place, never an explicit range.
    [ Fact( DisplayName = "Coincident milestones keep their library order and run to the next distinct place across chapters" ) ]
    public async Task CoincidentMilestones()
    {
        var book = await LocatorBook();
        var first = Coordinate( KantA, Label( "20" ), LocatorChapterOne, "b", "Zweiter Absatz" );
        var second = Coordinate( KantA, Label( "21" ), LocatorChapterOne, "b", "Zweiter Absatz" );
        var range = Coordinate( KantA, Label( "22" ), LocatorChapterOne, "b", "Zweiter Absatz" ) with
        {
            End = new( LocatorChapterOne, "b", "über Zeit.", 15 )
        };
        var last = Coordinate( KantA, Label( "23" ), LocatorChapterTwo, "d", "Vierter Absatz" );
        var other = Coordinate( KantB, Label( "34" ), LocatorChapterOne, "c", "Dritter Absatz" );
        var library = LocatorSystems() with
        {
            Coordinates = [ last, second, range, other, first ]
        };
        library.Validate();
        var map = ReferenceMap.Build( book, library, KantA.Id, ct: TestContext.Current.CancellationToken );
        Assert.True( map.Extents.Select( extent => extent.Coordinate ).SequenceEqual( [ second, range, first, last ] ) );
        var start = map.Extents[ 0 ].Start;
        var next = map.Extents[ 3 ].Start;
        Assert.True( map.Extents[ 0 ].End == next && map.Extents[ 2 ].End == next && next.Path == LocatorChapterTwo );
        Assert.True( map.Extents[ 1 ].End == start with
        {
            Offset = start.Offset + "Zweiter Absatz über Zeit.".Length
        } );
        Assert.True( map.Extents[ 3 ].End == new ReferencePlace( 2, LocatorGreek, book.GetDocumentSource( LocatorGreek ).Length ) );
    }

    // #659: an empty selection must honor the same cancellation contract as a populated map.
    [ Fact( DisplayName = "A cancelled reference map stops even when the requested side has no matching labels" ) ]
    public async Task CancelledMap()
    {
        var book = await LocatorBook();
        var library = LocatorSystems();
        var cancelled = new CancellationToken( true );
        Assert.True( Throws<OperationCanceledException>( () => ReferenceMap.Build( book, BookSide.Original, library, KantA.Id, cancelled ) ) );
    }

    // #608/#659: generating a page list from the original navigation source used to overwrite markers in that document.
    [ Fact( DisplayName = "A navigation document in the spine retains both its new marker and the page list that targets it" ) ]
    public async Task ExportInNavigationDocument()
    {
        const string text = "Erster Absatz über Raum.";
        var source = LocatorChapter( $"<nav epub:type='toc'><ol><li><a href='#a'>Kant</a></li></ol></nav><p id='a'>{text}</p>" );
        var book = await EpubBook( "navigation.epub", "package.opf", new Dictionary<string, string>
        {
            [ "package.opf" ] = $"""
                <package xmlns="http://www.idpf.org/2007/opf" version="3.0">
                  <metadata/>
                  <manifest><item id="toc" href="{LocatorNavigation}" media-type="application/xhtml+xml" properties="nav"/></manifest>
                  <spine><itemref idref="toc"/></spine>
                </package>
                """,
            [ LocatorNavigation ] = source
        } );
        var library = LocatorSystems() with
        {
            Coordinates = [ Coordinate( KantA, Label( "19" ), LocatorNavigation, "a", text ) ]
        };
        var exported = await ReferenceExport.ExportAsync( book, library, KantA.Id, pageList: true, ct: TestContext.Current.CancellationToken );
        var reopened = await Book.LoadBytesAsync( "navigation.epub", exported.Bytes, ct: TestContext.Current.CancellationToken );
        var marker = ReferenceExport.Read( reopened ).Single();
        var entry = PageList.Read( reopened ).Entries.Single();
        Assert.True( marker is { Label: "A19", PageBreak: true } && entry.Label == marker.Label );
        Assert.True( entry.Href.EndsWith( "#" + marker.Id, StringComparison.Ordinal ) && !string.IsNullOrEmpty( marker.Id ) );
        Assert.True( book.GetDocumentSource( LocatorNavigation ) == source && ReferenceExport.Read( book ).IsEmpty );
    }

    // Issue #608: "Find exact/range locators (including A51/B75)" and "Tests: multiple schemes, missing/ambiguous reference". Protects
    // that a label or range is looked up in every scheme that reads it, that a milestone runs to the next coordinate of its scheme (across
    // documents), an explicit range to its end anchor, and that a missing, unplaced, duplicate, uncertain or half-placed locator is reported
    // instead of being narrowed to one guessed place.
    [ Fact( DisplayName = "Canonical locators are found as labels and ranges in several schemes, and missing, unresolved, ambiguous and incomplete ones are reported" ) ]
    public async Task ReferenceLocatorLookup()
    {
        var book = await LocatorBook();
        var library = LocatorSystems();
        var one = book.GetDocumentSource( LocatorChapterOne );
        var two = book.GetDocumentSource( LocatorChapterTwo );
        var b75 = ReferenceNavigation.Search( book, library, " B75 ", ct: TestContext.Current.CancellationToken );
        Assert.True( b75.Select( lookup => ( lookup.Scheme.Id, lookup.Status ) ).SequenceEqual( [ ( KantB.Id, ReferenceLookupStatus.Found ), ( MeinerPages.Id, ReferenceLookupStatus.Missing ) ] ),
            "B75 was not found in the B pagination and reported missing in the free-text page scheme: " + Describe( b75 ) );
        Assert.True( b75[ 0 ].Span == ( new ReferencePlace( 1, LocatorChapterTwo, OffsetOf( two, "Vierter" ) ), new ReferencePlace( 1, LocatorChapterTwo, OffsetOf( two, "Fünfter" ) ) ), "B75 does not run from its anchor to the next B coordinate" );
        var a51 = ReferenceNavigation.Search( book, library, "A51", KantA.Id, ct: TestContext.Current.CancellationToken );
        Assert.True( a51 is [ { Status: ReferenceLookupStatus.Found, Places: [ { Coordinate.Label.Values: [ "51" ] } ] } ], "A51 was not found alone in the A pagination: " + Describe( a51 ) );
        Assert.True( ReferenceNavigation.Search( book, library, "xyz", KantA.Id, ct: TestContext.Current.CancellationToken ).IsEmpty
            && ReferenceNavigation.Search( book, library, " ", ct: TestContext.Current.CancellationToken ).IsEmpty,
            "Text that no chosen scheme reads produced a lookup" );
        var range = FindPrimaryLocator( "A19–20" );
        Assert.True( range is { Status: ReferenceLookupStatus.Found, Places.Length: 2 }
            && range.Span == ( new ReferencePlace( 0, LocatorChapterOne, OffsetOf( one, "Erster" ) ), new ReferencePlace( 0, LocatorChapterOne, OffsetOf( one, "Dritter" ) ) ),
            "The abbreviated range A19–20 does not run from A19 to the start of A21" );
        Assert.True( FindPrimaryLocator( "A19-A21" ).Span?.End == new ReferencePlace( 1, LocatorChapterTwo, OffsetOf( two, "Vierter" ) ), "A milestone did not run into the next document" );
        var stephanus = FindPrimaryLocator( "514a" );
        var greek = book.GetDocumentSource( LocatorGreek );
        Assert.True( stephanus.Span?.End == new ReferencePlace( 2, LocatorGreek, OffsetOf( greek, PlatoEnd ) + PlatoEnd.Length ), "Stephanus 514a does not end at its explicit end anchor" );
        Assert.True( FindPrimaryLocator( "A99" ) is { Status: ReferenceLookupStatus.Missing, Places.IsEmpty: true, Span: null }, "A label without a coordinate was not reported missing" );
        Assert.True( FindPrimaryLocator( "B275" ) is { Status: ReferenceLookupStatus.Unresolved, Places.IsEmpty: true, Unresolved: [ { Status: ReferenceCoordinateStatus.Unplaced } ] }, "An unplaced label was not reported unresolved" );
        Assert.True( FindPrimaryLocator( "B78" ) is { Status: ReferenceLookupStatus.Ambiguous, Places: [ { Coordinate.Label.Values: [ "76" ] } ], Span: null }, "An alternative reading was not reported as ambiguous" );
        Assert.True( FindPrimaryLocator( "A53" ) is { Status: ReferenceLookupStatus.Ambiguous, Places.Length: 1, Unresolved.Length: 1 }, "A duplicate label was narrowed to one place" );
        Assert.True( FindPrimaryLocator( "A21–60" ) is { Status: ReferenceLookupStatus.Incomplete, Places.Length: 4, Span: null }, "A range with an unplaced end was given an extent" );
        Assert.True( FindPrimaryLocator( "A20–53" ).Status == ReferenceLookupStatus.Ambiguous
            && FindPrimaryLocator( "A19–51" ).Status == ReferenceLookupStatus.Found, "Only an ambiguous bound may make a range ambiguous" );
        var maps = new[] { KantA, KantB, MeinerPages }.Select( scheme => ReferenceMap.Build( book, library, scheme.Id, ct: TestContext.Current.CancellationToken ) ).ToArray();
        Assert.True( At( one, "Zeit" ).SequenceEqual( [ "A20", "B34", "93" ] )
            && At( one, "nur in A" ).SequenceEqual( [ "A21", "93" ] )
            && At( one, "Transzendentale" ).Length == 0,
            "The coordinates at a place do not follow milestones, explicit ends and the text before the first marker" );
        return;
        ReferenceLookup FindPrimaryLocator( string text ) => ReferenceNavigation.Search( book, library, text, ct: TestContext.Current.CancellationToken ).First( lookup => lookup.Scheme.Id != MeinerPages.Id );
        string[] At( string source, string text ) => [ .. maps.SelectMany( map => map.At( new( 0, LocatorChapterOne, OffsetOf( source, text ) ) ).Select( extent => map.Scheme.Format( extent.Coordinate.Label ) ) ) ];
        static string Describe( IEnumerable<ReferenceLookup> lookups ) => string.Join( "; ", lookups.Select( lookup => $"{lookup.Scheme.Id} {lookup.Status} {lookup.Places.Length}" ) );
    }

    // Issue #608: "copy a selected quotation with the chosen edition/scheme locator" and "Tests: exact text selection, missing/ambiguous
    // reference". Protects that the quotation is the selected text as it reads (markup removed, entities decoded, white space collapsed),
    // that each chosen scheme cites the coordinates holding its first and last character, that a gap or the text before the first marker
    // is reported instead of cited, and that a selection inside a tag, outside the reading order or in a pending draft is refused.
    [ Fact( DisplayName = "A selected quotation is copied as it reads with its locator in each chosen scheme, and uncovered or unusable selections are reported" ) ]
    public async Task ReferenceQuotations()
    {
        var book = await LocatorBook();
        var library = LocatorSystems();
        var one = book.GetDocumentSource( LocatorChapterOne );
        var two = book.GetDocumentSource( LocatorChapterTwo );
        string[] all = [ KantA.Id, KantB.Id, MeinerPages.Id, Stephanus.Id ];
        var across = Quote( LocatorChapterOne, one, OffsetOf( one, "über Raum." ), OffsetOf( one, "Zweiter" ) + "Zweiter".Length, all );
        Assert.True( across.Text == "über Raum. Zweiter"
            && Cited( across ).SequenceEqual( [ "A19–20", "B33–34", "93" ] )
            && across.Uncovered.Single() == Stephanus,
            $"A quotation across two paragraphs was not cited in each scheme: {across.Text} {string.Join( ", ", Cited( across ) )}" );
        var marked = Quote( LocatorChapterTwo, two, OffsetOf( two, "mit &amp;" ), OffsetOf( two, "Betonung</em>" ) + "Betonung</em>".Length, [ KantA.Id, KantB.Id ] );
        Assert.True( marked.Text == "mit & Zeichen und Betonung"
            && Cited( marked ).SequenceEqual( [ "A52–53", "B76" ] )
            && marked.Citations.All( citation => citation.Ambiguous ),
            $"Markup, an entity or an ambiguous label was not handled: {marked.Text} {string.Join( ", ", Cited( marked ) )}" );
        Assert.True( Quote( LocatorChapterTwo, two, OffsetOf( two, "Fünfter" ), OffsetOf( two, "Fünfter" ) + 7, [ KantA.Id ] ).Citations is [ { Ambiguous: false, Text: "A52" } ],
            "A selection inside one certain coordinate is not that label" );
        var gap = Quote( LocatorChapterOne, one, OffsetOf( one, "nur in A" ), OffsetOf( one, "nur in A" ) + 8, [ KantA.Id, KantB.Id ] );
        Assert.True( Cited( gap ).SequenceEqual( [ "A21" ] )
            && gap.Uncovered.Single() == KantB, "An A-only passage after an explicit B range was given a B locator" );
        var heading = Quote( LocatorChapterOne, one, OffsetOf( one, "Ästhetik" ), OffsetOf( one, "Ästhetik" ) + 8, [ KantA.Id ] );
        Assert.True( heading.Citations.IsEmpty && heading.Uncovered.Single() == KantA, "Text before the first coordinate was cited" );
        CheckQuotationRefusal<InvalidDataException>( () => Quote( LocatorChapterOne, one, OffsetOf( one, "id='a'" ), OffsetOf( one, "Erster" ), all ), ReferencesErrors.SelectQuotationText );
        CheckQuotationRefusal<InvalidDataException>( () => Quote( LocatorChapterOne, one, OffsetOf( one, "</p>" ), OffsetOf( one, "</p>" ), all ), ReferencesErrors.SelectQuotationText );
        CheckQuotationRefusal<InvalidDataException>( () => Quote( LocatorNavigation, book.GetDocumentSource( LocatorNavigation ), 0, 10, all ), ReferencesErrors.SelectQuotationText );
        var draft = one.Replace( "Erster", "Erstes", StringComparison.Ordinal );
        CheckQuotationRefusal<BookOperationRefusedException>( () => Quote( LocatorChapterOne, draft, OffsetOf( draft, "Erstes" ), OffsetOf( draft, "Raum" ), all ), ReferencesErrors.ReferenceQuotationDraftPending );
        CheckQuotationRefusal<BookOperationRefusedException>( () => ReferenceMap.Build( book, library, "unknown", ct: TestContext.Current.CancellationToken ), ReferencesErrors.ReferenceSchemeUnavailable );
        return;
        ReferenceQuotation Quote( string path, string source, int start, int end, string[] schemes ) => ReferenceNavigation.Quote( book, library, schemes, path, source, end, start, ct: TestContext.Current.CancellationToken );
        static string[] Cited( ReferenceQuotation quotation ) => [ .. quotation.Citations.Select( citation => citation.Text ) ];
        static void CheckQuotationRefusal<TException>( Action action, string message )
            where TException : Exception
        {
            try
            {
                action();
            }
            catch ( TException error ) when ( error.Message == message )
            {
                return;
            }

            throw new CheckFailedException( "Expected the refusal: " + message );
        }
    }

    // Issue #608: "Distinguish source pages, canonical references and generated print page numbers. Reflow, font/zoom and print profile
    // must not alter canonical locators" and "Tests: independent reading/print states". Protects that lookups and citations depend on
    // the committed text and reference systems only, that the book's own page-break markers (source pages, #435) are not reference
    // coordinates, and that print page labels (#590) are a third, separate numbering.
    [ Fact( DisplayName = "Canonical locators do not change with the reading view, zoom, fonts or print profile and stay apart from source and print pages" ) ]
    public async Task ReferenceLocatorIndependence()
    {
        var session = new EditingSession( new()
        {
            After = await LocatorBook( "<span epub:type='pagebreak' role='doc-pagebreak' id='p93' aria-label='93'></span>" )
        } );
        session.ChangeReferences( session.Project.References, LocatorSystems() );
        var book = session.Project.After!;
        var two = book.GetDocumentSource( LocatorChapterTwo );
        var before = Snapshot();
        var view = session.Workspace.ViewFor( BookSide.Revision, LocatorChapterTwo );
        view.Zoom = 3;
        view.SourceZoom = 2;
        view.SourceFontSize = 40;
        view.Reading = new( new( BookSide.Revision, LocatorChapterTwo, "e", 5 ), .75 );
        session.Workspace.PrintProfile = "a5-large-print";
        Assert.True( Snapshot() == before, "A view, zoom, font, reading position or print profile changed a canonical locator" );
        var pages = SourcePages.Read( book );
        Assert.True( pages.Pages.Single().Label == "93"
            && ReferenceMap.Build( book, session.Project.References, KantA.Id, ct: TestContext.Current.CancellationToken ).Extents.Length == 6,
            "The book's source page markers and the reference coordinates are not separate systems" );
        var meiner = ReferenceNavigation.Search( book, session.Project.References, "93", MeinerPages.Id, ct: TestContext.Current.CancellationToken ).Single();
        Assert.True( meiner.Span?.Start.Path == LocatorChapterOne
            && pages.Pages[ 0 ].Path == LocatorChapterTwo, "The printed page 93 of the edition's coordinates was confused with the book's own page marker 93" );
        // #608 (9db97e3e). "ii" is the label a lower-roman print numbering gives its second page. The print model left
        // Core (#649), so the label is stated here and its generation stays with the print suites (PrintPageMap, PrintRunning).
        Assert.True( ReferenceNavigation.Search( book, session.Project.References, "ii", KantA.Id, ct: TestContext.Current.CancellationToken ).IsEmpty, "A generated print page label was read as a canonical locator" );
        Assert.True( book.GetDocumentSource( LocatorChapterTwo ) == two, "Looking up locators changed the revision" );
        return;
        string Snapshot()
        {
            var library = session.Project.References;
            var found = string.Join( "|",
                new[]
{
    "A51", "B75", "A19–21", "514a", "B78"
}.SelectMany( text => ReferenceNavigation.Search( book, library, text, ct: TestContext.Current.CancellationToken ) ).Select( lookup => $"{lookup.Scheme.Format( lookup.Locator )} {lookup.Status} {lookup.Span}" ) );
            var quoted = ReferenceNavigation.Quote( book,
                library,
                [ KantA.Id, KantB.Id ],
                LocatorChapterTwo,
                book.GetDocumentSource( LocatorChapterTwo ),
                OffsetOf( two, "Vierter" ),
                OffsetOf( two, "Zeichen" ),
                ct: TestContext.Current.CancellationToken );
            return found + "|" + quoted.Text + " " + string.Join( ",", quoted.Citations.Select( citation => citation.Text ) );
        }
    }

    // Issue #608: "preserve readable markers and appropriate portable EPUB XHTML/nav metadata on export" and "Tests: offline export/reopen,
    // no leakage of private notes". Protects that an explicit export writes visible bracketed markers, standard page-break semantics and a
    // page-list nav for one source pagination only (never over an existing pagination, never for a canonical scheme, never for an
    // uncertain or repeated label), that the reopened EPUB reads the markers and page list back, and that the revision, the project and
    // private data (annotations, provenance evidence, scan hashes, coordinate IDs, citation records) stay out of the copy.
    [ Fact( DisplayName = "A reference export writes readable markers and one source pagination as the EPUB page list, reopens offline and leaks no private data" ) ]
    public async Task ReferenceExportRoundTrip()
    {
        var session = new EditingSession( new()
        {
            After = await LocatorBook()
        } );
        var library = LocatorSystems();
        session.ChangeReferences( session.Project.References, library );
        session.ChangeAnnotations( session.Workspace.Annotations, [ new( "note-1", AnnotationKind.Note, "#ffcc00", BookSide.Revision, LocatorChapterOne, 40, 6, "Erster", PrivateNote ) ] );
        var revision = session.Project.After!;
        var resources = revision.Resources.ToDictionary( entry => entry.Key, entry => entry.Value.ToArray() );
        var history = session.HistoryCount;
        var pages = await ReferenceExport.ExportAsync( revision, library, KantA.Id, pageList: true, ct: TestContext.Current.CancellationToken );
        Assert.True( pages.Report == new ReferenceExportReport( KantA.Id, 6, 5, 1, 1, 0, ReferencePageListOutcome.Written ), "The A pagination export report is wrong: " + pages.Report );
        var reopened = await Book.LoadBytesAsync( "exported.epub", pages.Bytes, ct: TestContext.Current.CancellationToken );
        var markers = ReferenceExport.Read( reopened );
        Assert.True( markers.Select( marker => ( marker.Scheme, marker.Label, marker.PageBreak ) ).SequenceEqual( [ ( KantA.Id, "A19", true ),
            ( KantA.Id, "A20", true ),
            ( KantA.Id, "A21", true ),
            ( KantA.Id, "A51", true ),
            ( KantA.Id, "A52", true ),
            ( KantA.Id, "A53", false ) ] ),
            "The reopened EPUB does not read the markers back in reading order" );
        var listed = SourcePages.Read( reopened );
        Assert.True( listed is { Origin: SourcePageOrigin.PageList, Unresolved: 0 }
            && listed.Pages.Select( page => page.Label ).SequenceEqual( [ "A19", "A20", "A21", "A51", "A52" ] ),
            "The page list does not lead to the page-break markers" );
        Assert.True( PageList.Rows( reopened, LocatorNavigation, PageList.Read( reopened ).Entries ).All( row => row.Problem is null ), "The exported page list is not a valid page list" );
        var one = reopened.GetDocumentSource( LocatorChapterOne );
        Assert.True( one.Contains( "id=\"bookproof-reference-1\"", StringComparison.Ordinal )
            && one.Contains( "aria-label=\"A19\"", StringComparison.Ordinal )
            && one.Contains( "doc-pagebreak", StringComparison.Ordinal )
            && reopened.Documents[ 0 ].Dom.Body!.TextContent.Contains( "[A19]Erster Absatz über Raum.", StringComparison.Ordinal ),
            "A page-break marker is not readable and accessible before its text" );
        CheckXhtmlDocument( one );
        var parallel = await ReferenceExport.ExportAsync( revision, library, KantB.Id, pageList: false, ct: TestContext.Current.CancellationToken );
        var text = string.Concat( ( await Book.LoadBytesAsync( "b.epub", parallel.Bytes, ct: TestContext.Current.CancellationToken ) ).Documents.Select( document => document.Dom.Body!.TextContent ) );
        Assert.True( parallel.Report is { Markers: 4, PageListEntries: 0, Ambiguous: 1, PageList: ReferencePageListOutcome.NotRequested }
            && text.Contains( "[B33]Erster", StringComparison.Ordinal )
            && text.Contains( "[B76 / B78]Fünfter", StringComparison.Ordinal ),
            "Readable markers without a page list did not keep both readings of an uncertain label: " + text );
        var ( canonical, canonicalMarkers ) = await ExportStephanusAsync( revision, library );
        Assert.True( canonical.Report is { Markers: 1, PageListEntries: 0, PageList: ReferencePageListOutcome.NotAPagination }
            && canonicalMarkers is [ { Label: "514a", PageBreak: false } ],
            "A canonical scheme was written as a page list" );
        var existing = await ReferenceExport.ExportAsync( await LocatorBook( "<span epub:type='pagebreak' role='doc-pagebreak' id='p93' aria-label='93'></span>" ), library, KantA.Id, pageList: true, ct: TestContext.Current.CancellationToken );
        Assert.True( existing.Report is { Markers: 6, PageListEntries: 0, PageList: ReferencePageListOutcome.ExistingPagination }, "An existing pagination was overlaid by another source" );
        var exported = new StringBuilder();
        foreach ( var bytes in new[]
        {
            pages.Bytes,
            parallel.Bytes,
            canonical.Bytes,
            existing.Bytes
        }

        )
        {
            exported.Append( Encoding.UTF8.GetString( bytes ) ).AppendJoin( "", ( await Book.LoadBytesAsync( "copy.epub", bytes, ct: TestContext.Current.CancellationToken ) ).Resources.Values.Select( Book.Decode ) );
        }

        string[] secrets = [ PrivateNote, PrivateEvidence, PrivateScan, "MEINER98", "kant-kdrv-1781", .. library.Coordinates.Select( coordinate => coordinate.Id.ToString() ) ];
        Assert.True( secrets.All( secret => !exported.ToString().Contains( secret, StringComparison.Ordinal ) ), "The export carried private notes, provenance or project-only identities" );
        Assert.True( revision.Resources.All( entry => entry.Value.SequenceEqual( resources[ entry.Key ] ) )
            && session.HistoryCount == history
            && ReferenceEquals( session.Project.References, library ),
            "Exporting changed the revision, the history or the reference systems" );
        Assert.True( ReferenceExport.Read( revision ).IsEmpty
            && SourcePages.Read( revision ).Origin == SourcePageOrigin.None, "The revision received the exported markers" );
        var plain = await ChapterBook( ( "only.xhtml", "<p id='x'>Erster Absatz.</p>" ) );
        var bare = new ReferenceSystemLibrary
        {
            Works = library.Works,
            Sources = library.Sources,
            Schemes = [ KantA ],
            Coordinates = [ Coordinate( KantA, Label( "1" ), "only.xhtml", "x", "Erster" ) ]
        };
        Assert.True( ( await ReferenceExport.ExportAsync( plain, bare, KantA.Id, pageList: true, ct: TestContext.Current.CancellationToken ) ).Report.PageList == ReferencePageListOutcome.NoNavigation, "A book without a navigation document was given a page list" );
    }

    // Issue #686 ("range-end import/export"), transferred from the #608 open point "explicit ranges get no end markers": an explicit
    // range (B34 and Stephanus 514a end at their End anchors) gets an empty end marker naming its scheme and label right after its last
    // characters, the visible text and the start markers stay as #608 wrote them, a milestone gets none, the report counts the ends,
    // and ReferenceExport.Read pairs each end with its start on reopen, so the gap after a range survives the export.
    [ Fact( DisplayName = "An exported explicit range closes with an empty end marker after its last characters, and reopening pairs it with its start" ) ]
    public async Task ReferenceExportRangeEnds()
    {
        var revision = await LocatorBook();
        var library = LocatorSystems();
        var parallel = await ReferenceExport.ExportAsync( revision, library, KantB.Id, pageList: false, ct: TestContext.Current.CancellationToken );
        var reopened = await Book.LoadBytesAsync( "b.epub", parallel.Bytes, ct: TestContext.Current.CancellationToken );
        var markers = ReferenceExport.Read( reopened );
        Assert.True( parallel.Report is { Markers: 4, RangeEnds: 1 }
            && markers.Length == 4, "The B export did not count one range end: " + parallel.Report );
        Assert.True( markers.Single( marker => marker.Label == "B34" ) is { EndPath: LocatorChapterOne, EndId: { Length: > 0 } end }
            && markers.Where( marker => marker.Label != "B34" ).All( marker => marker is { EndPath: null, EndId: null } )
            && Regex.IsMatch( reopened.GetDocumentSource( LocatorChapterOne ), $"über Zeit\\.<span id=\"{end}\" {ReferenceExport.SchemeAttribute}=\"{KantB.Id}\" {ReferenceExport.EndAttribute}=\"B34\"[^>]*></span></p>" ),
            "The B34 range does not end with an empty marker written as a pair after its last characters: " + string.Join( " | ", markers ) );
        var text = string.Concat( reopened.Documents.Select( document => document.Dom.Body!.TextContent ) );
        Assert.True( text.Contains( "[B34]Zweiter Absatz über Zeit.\nDritter Absatz nur in A.", StringComparison.Ordinal ), "The end marker changed the text a reader sees: " + text );
        foreach ( var document in reopened.Documents )
        {
            CheckXhtmlDocument( reopened.GetDocumentSource( document.Path ) );
        }

        var ( canonical, canonicalMarkers ) = await ExportStephanusAsync( revision, library );
        Assert.True( canonical.Report is { Markers: 1, RangeEnds: 1 }
            && canonicalMarkers is [ { Label: "514a", PageBreak: false, EndPath: LocatorGreek, EndId: not null } ],
            "The Stephanus range did not keep its end on reopen" );
        var pages = await ReferenceExport.ExportAsync( revision, library, KantA.Id, pageList: true, ct: TestContext.Current.CancellationToken );
        Assert.True( pages.Report.RangeEnds == 0
            && ReferenceExport.Read( await Book.LoadBytesAsync( "a.epub", pages.Bytes, ct: TestContext.Current.CancellationToken ) ).All( marker => marker.EndId is null ),
            "Milestones were given end markers" );
    }
}
