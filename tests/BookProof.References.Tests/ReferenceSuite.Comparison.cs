using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using Vipl.BookProof.Core.Localization;
using Vipl.BookProof.References.Localization;
using Vipl.BookProof.UI.Localization;
using Xunit;

namespace Vipl.BookProof.References.Tests;

/// <summary>
/// Issue #609 (parent #605): compare editions by canonical references and explicit correspondences. The Aristotle fixture is a Greek
/// original and a partial English translation that both carry Bekker coordinates; the Kant fixture is an A-edition revision and a
/// B-edition original with confirmed A/B correspondences, marginal B numbers in the A text and a scan whose evidence holds some labels.
/// </summary>
public sealed partial class ReferenceSuite
{
    private const string EthicsGreek = "ethics-gr.xhtml";
    private const string EthicsEnglish = "ethics-en.xhtml";
    private const string KantFirst = "kant-a.xhtml";
    private const string KantSecond = "kant-b.xhtml";
    private const string ComparedScan = "1f1e2d3c4b5a69788796a5b4c3d2e1f00f1e2d3c4b5a69788796a5b4c3d2e1f1";
    private const string OtherScan = "2f1e2d3c4b5a69788796a5b4c3d2e1f00f1e2d3c4b5a69788796a5b4c3d2e1f2";
    private const string ConcordanceBasis = "Akademie-Ausgabe III, Konkordanz A/B";

    private static Task<Book> EthicsOriginal() => ChapterBook( ( EthicsGreek, "<p id='g1'>Πᾶσα τέχνη καὶ πᾶσα μέθοδος, ὁμοίως δὲ πρᾶξίς τε καὶ προαίρεσις.</p>\n" + "<p id='g2'>Πολλῶν δὲ πράξεων οὐσῶν καὶ τεχνῶν καὶ ἐπιστημῶν.</p>\n<p id='g3'>Εἰ δή τι τέλος ἐστὶ τῶν πρακτῶν.</p>\n" + "<p id='g4'>Λέγωμεν δ᾽ ἀναλαβόντες, ἐπειδὴ πᾶσα γνῶσις.</p>" ) );
    /// <summary>A partial translation: no passage at 1094a6, 1094a18 repeated in a note and 1095a14 read uncertainly as 1095a15.</summary>
    private static Task<Book> EthicsTranslation() => ChapterBook( ( EthicsEnglish, "<p id='r1'>Every art and every inquiry aims at some good.</p>\n" + "<p id='r3'>If, then, there is some end of the things we do.</p>\n<p id='r3n'>Note: some end of the things we do, again.</p>\n" + "<p id='r4'>Let us resume our inquiry, since all knowledge aims at good.</p>" ) );

    private static ReferenceCoordinate Bekkered( string line, string path, string id, string text, BookSide side ) => Coordinate( Bekker, BekkerLabel( line ), path, id, text ) with
    {
        Side = side
    };

    private static ReferenceLabel BekkerLabel( string written ) => Bekker.Parse( written ) ?? throw new InvalidOperationException( written );

    private static ReferenceSystemLibrary EthicsSystems() => new()
    {
        Works = [ new( "aristotle-ethics", "Ἠθικὰ Νικομάχεια" ) ],
        Schemes = [ Bekker ],
        Coordinates = [ Bekkered( "1094a1", EthicsGreek, "g1", "Πᾶσα τέχνη", BookSide.Original ),
            Bekkered( "1094a6", EthicsGreek, "g2", "Πολλῶν δὲ", BookSide.Original ),
            Bekkered( "1094a18", EthicsGreek, "g3", "Εἰ δή", BookSide.Original ),
            Bekkered( "1095a14", EthicsGreek, "g4", "Λέγωμεν", BookSide.Original ),
            new( Guid.NewGuid(), Bekker.Id, BekkerLabel( "1096a11" ) )
        {
            Side = BookSide.Original
        },
            Bekkered( "1094a1", EthicsEnglish, "r1", "Every art", BookSide.Revision ),
            Bekkered( "1094a18", EthicsEnglish, "r3", "If, then", BookSide.Revision ),
            Bekkered( "1094a18", EthicsEnglish, "r3n", "Note: some", BookSide.Revision ),
            Bekkered( "1095a14", EthicsEnglish, "r4", "Let us resume", BookSide.Revision )with
        {
            Alternatives = [ BekkerLabel( "1095a15" ) ]
        }

        ]
    };

    private static Task<Book> KantFirstEdition() => ChapterBook( ( KantFirst, "<p id='p1'>Die transzendentale Ästhetik ist die Wissenschaft.</p>\n" + "<p id='p2'>Der Raum ist kein empirischer Begriff.</p>\n<p id='p3'>Der Raum ist eine notwendige Vorstellung.</p>\n" + "<p id='p4'>Von den Paralogismen der reinen Vernunft.</p>" ) );

    private static Task<Book> KantSecondEdition() => ChapterBook( ( KantSecond, "<p id='q1'>Die transzendentale Ästhetik ist die Wissenschaft.</p>\n" + "<p id='q2'>Der Raum ist kein empirischer Begriff.</p>\n<p id='q3'>Der Raum ist eine notwendige Vorstellung a priori.</p>\n" + "<p id='q4'>Zusatz der zweiten Auflage.</p>\n<p id='q5'>Widerlegung des Idealismus.</p>" ) );

    private static ReferenceLocator Kant( ReferenceScheme scheme, string written ) => scheme.ParseLocator( written ) ?? throw new InvalidOperationException( written );

    private static ReferenceCorrespondence Corresponding( string from, string to, ReferenceScheme? toScheme = null ) => new( Guid.NewGuid(),
        Kant( from.StartsWith( 'B' ) ? KantB : KantA, from ),
        Kant( toScheme ?? KantB, to ),
        new( ReferenceCertainty.Verified )
        {
            Source = "kant-kdrv-1787",
            Evidence = ConcordanceBasis
        } );
    /// <summary>
    /// A in the revision with the marginal B33 and a contradicting B34; B in the original; scan evidence for A19–21 and B34, an unplaced
    /// uncertain B280 and a B35 read on another scan; correspondences A19/B33, A20/B34, A21 split into B35 and B36, A19–21/B33–36 and B33/Meiner 93.
    /// </summary>
    private static ReferenceSystemLibrary KantEditionSystems()
    {
        return new()
        {
            Works = [ new( "kant-kdrv", "Kritik der reinen Vernunft" ) ],
            Sources = [ new( "kant-kdrv-1781", "kant-kdrv", "Erste Auflage" ), new( "kant-kdrv-1787", "kant-kdrv", "Zweite Auflage" ), new( "kant-kdrv-meiner", "kant-kdrv", "Meiner" ) ],
            Schemes = [ KantA, KantB, MeinerPages ],
            Coordinates = [ Edition( KantA, "19", KantFirst, "p1", "Die transzendentale", BookSide.Revision, 3 ),
                Edition( KantB, "33", KantFirst, "p1", "Die transzendentale", BookSide.Revision ),
                Edition( KantA, "20", KantFirst, "p2", "Der Raum ist kein", BookSide.Revision, 4 ),
                Edition( KantA, "21", KantFirst, "p3", "Der Raum ist eine", BookSide.Revision, 5 ),
                Edition( KantB, "34", KantFirst, "p3", "Der Raum ist eine", BookSide.Revision, 5 ),
                Edition( KantA, "341", KantFirst, "p4", "Von den Paralogismen", BookSide.Revision ),
                Edition( KantB, "33", KantSecond, "q1", "Die transzendentale", BookSide.Original ),
                Edition( KantB, "34", KantSecond, "q2", "Der Raum ist kein", BookSide.Original ),
                Edition( KantB, "35", KantSecond, "q3", "Der Raum ist eine", BookSide.Original, 6, OtherScan ),
                Edition( KantB, "36", KantSecond, "q4", "Zusatz", BookSide.Original ),
                Edition( KantB, "274", KantSecond, "q5", "Widerlegung", BookSide.Original ),
                new( Guid.NewGuid(), KantB.Id, Label( "280" ) )
            {
                Side = BookSide.Original,
                Alternatives = [ Label( "286" ) ],
                Provenance = new( ReferenceCertainty.Observed )
                {
                    Scan = ComparedScan,
                    PdfPage = 8
                }
            }

            ],
            Correspondences = [ Corresponding( "A19", "B33" ),
                Corresponding( "A20", "B34" ),
                Corresponding( "A21", "B35" ),
                Corresponding( "A21", "B36" ),
                Corresponding( "A19–21", "B33–36" ),
                Corresponding( "B33", "93", MeinerPages ) ]
        };
        ReferenceCoordinate Edition( ReferenceScheme scheme, string label, string path, string id, string text, BookSide side, int? page = null, string scan = ComparedScan ) => Coordinate( scheme, Label( label ), path, id, text ) with
        {
            Side = side,
            Provenance = page is null ? null : new( ReferenceCertainty.Observed )
            {
                Scan = scan,
                PdfPage = page
            }
        };
    }

    // Issue #609: "match textual ranges across editions/translations with equivalent canonical coordinates", "Test Aristotle/Bekker ...,
    // partial editions, repeated labels, no-match and ambiguous cases ... and exact navigation". Protects that the same Bekker label is
    // matched by its own coordinates in each text (the read-only original and the revision), with the exact source span to navigate to,
    // and that a passage absent from a partial edition, a repeated or uncertain label, an unplaced label and a range with an absent bound
    // are reported instead of being aligned by similarity.
    [ Fact( DisplayName = "Bekker references are matched across an original and a partial translation, and missing, repeated, uncertain and unplaced labels are reported" ) ]
    public async Task BekkerEditionComparison()
    {
        var ( original, translation ) = ( await EthicsOriginal(), await EthicsTranslation() );
        var bytes = original.OriginalContent.ToArray();
        var library = EthicsSystems();
        ReferenceWitness[] witnesses = [ ReferenceWitness.Text( BookSide.Revision, translation ), ReferenceWitness.Text( BookSide.Original, original ) ];
        var greek = original.GetDocumentSource( EthicsGreek );
        var english = translation.GetDocumentSource( EthicsEnglish );
        var first = Compared( "1094a1" );
        Assert.True( first.Equivalents is [ { Correspondence: null, Partial: false } ]
            && Statuses( first ).SequenceEqual( [ ReferenceMatchStatus.Exact, ReferenceMatchStatus.Exact ] ), "1094a1 was not matched exactly in both texts" );
        Assert.True( first.Target( witnesses[ 0 ] )?.Span == ( new ReferencePlace( 0, EthicsEnglish, OffsetOf( english, "Every art" ) ), new ReferencePlace( 0, EthicsEnglish, OffsetOf( english, "If, then" ) ) )
            && first.Target( witnesses[ 1 ] )?.Span == ( new ReferencePlace( 0, EthicsGreek, OffsetOf( greek, "Πᾶσα τέχνη" ) ), new ReferencePlace( 0, EthicsGreek, OffsetOf( greek, "Πολλῶν" ) ) ),
            "1094a1 does not lead to its exact passage in each text" );
        Assert.True( Statuses( Compared( "1094a6" ) ).SequenceEqual( [ ReferenceMatchStatus.Missing, ReferenceMatchStatus.Exact ] ), "A passage absent from the partial translation was not reported missing" );
        var repeated = Compared( "1094a18" );
        Assert.True( Statuses( repeated ).SequenceEqual( [ ReferenceMatchStatus.Ambiguous, ReferenceMatchStatus.Exact ] )
            && repeated.Equivalents[ 0 ].Matches[ 0 ].Lookup!.Places.Length == 2
            && repeated.Target( witnesses[ 0 ] ) is null
            && repeated.Target( witnesses[ 1 ] ) is not null,
            "A label repeated in the translation was narrowed to one place" );
        Assert.True( Statuses( Compared( "1095a15" ) ).SequenceEqual( [ ReferenceMatchStatus.Ambiguous, ReferenceMatchStatus.Missing ] ), "An uncertain reading was not reported ambiguous" );
        Assert.True( Statuses( Compared( "1096a11" ) ).SequenceEqual( [ ReferenceMatchStatus.Missing, ReferenceMatchStatus.Unresolved ] ), "An unplaced label was not reported unresolved" );
        var none = Compared( "1099a1" );
        Assert.True( Statuses( none ).All( status => status == ReferenceMatchStatus.Missing )
            && none.Target( witnesses[ 0 ] ) is null
            && none.Target( witnesses[ 1 ] ) is null,
            "A label no text has was matched" );
        var range = Compared( "1094a1–6" );
        Assert.True( Statuses( range ).SequenceEqual( [ ReferenceMatchStatus.Incomplete, ReferenceMatchStatus.Exact ] )
            && range.Equivalents[ 0 ].Matches[ 1 ].Span?.End == new ReferencePlace( 0, EthicsGreek, OffsetOf( greek, "Εἰ δή" ) ),
            "A range was not matched in the full edition or not reported incomplete in the partial one" );
        Assert.True( library.Resolve( translation ).All( state => state.Coordinate.Side == BookSide.Revision )
            && library.Resolve( original, BookSide.Original ).Single( state => state.Coordinate.Label == BekkerLabel( "1094a1" ) ) is { Status: ReferenceCoordinateStatus.Resolved, Duplicate: false },
            "The same label in two texts was resolved across sides or reported as a repetition" );
        Assert.True( original.OriginalContent.SequenceEqual( bytes )
            && original.GetDocumentSource( EthicsGreek ) == greek, "Comparing changed the read-only original" );
        return;
        ReferenceComparison Compared( string written ) => ReferenceComparisons.Compare( library,
            new( Bekker.Id, BekkerLabel( written.Split( '–' )[ 0 ] ), written.Contains( '–' ) ? BekkerLabel( "1094a" + written.Split( '–' )[ 1 ] ) : null ),
            witnesses,
            ct: TestContext.Current.CancellationToken );
    }

    // Issue #609: "Represent one-to-many, missing, conflicting and ambiguous matches explicitly; no forced similarity alignment or invented
    // crosswalk", "Test ... Kant A/B fixtures". Protects that an A locator reaches the B edition only through correspondences a person
    // confirmed (in either direction, never chained through a third scheme), that a split passage is one-to-many and chooses no place, that
    // a correspondence covering more than the locator is marked partial, that a text or scan placing the two locators apart reports the
    // correspondence as conflicting, and that A-only and B-only passages have no match.
    [ Fact( DisplayName = "Kant A and B editions are matched through confirmed correspondences with one-to-many, partial, conflicting and no-match cases" ) ]
    public async Task KantEditionComparison()
    {
        var ( revision, original ) = ( await KantFirstEdition(), await KantSecondEdition() );
        var library = KantEditionSystems();
        ReferenceWitness[] witnesses = [ ReferenceWitness.Text( BookSide.Revision, revision ), ReferenceWitness.Text( BookSide.Original, original ), ReferenceWitness.OfScan( ComparedScan ) ];
        var second = original.GetDocumentSource( KantSecond );
        var a19 = CompareKantLabel( KantA, "A19" );
        Assert.True( a19.Equivalents.Select( equivalent => ( Format( equivalent.Locator ), equivalent.Partial ) ).SequenceEqual( [ ( "A19", false ), ( "B33", false ), ( "B33–36", true ) ] ),
            "A19 did not lead to exactly its confirmed B locators, or chained through the Meiner page: " + Describe( a19 ) );
        Assert.True( Rows( a19 ).SequenceEqual( [ "A19 Exact Missing Exact", "B33 Exact Exact Missing", "B33–36 Incomplete Exact Incomplete" ] ), "A19 was matched wrongly: " + Describe( a19 ) );
        Assert.True( a19.Target( witnesses[ 1 ] ) is { Status: ReferenceMatchStatus.Exact } shown
            && shown.Span?.Start == new ReferencePlace( 0, KantSecond, OffsetOf( second, "Die transzendentale" ) )
            && a19.Target( witnesses[ 2 ] )?.Pages.SequenceEqual( [ 3 ] ) == true
            && a19.Equivalents[ 1 ].Correspondence?.Provenance.Evidence == ConcordanceBasis,
            "A19 does not lead to B33 in the B edition and to its scan page with the recorded basis" );
        // #675. Rebuilding the same scan match preserves equality, but a different page changes the target.
        var hit = Assert.IsType<ReferenceWitnessMatch>( a19.Target( witnesses[ 2 ] ) );
        var copy = hit with
        {
            Pages = [ 3 ]
        };
        Assert.Equal( hit, copy );
        Assert.Equal( hit.GetHashCode(), copy.GetHashCode() );
        Assert.NotEqual( hit, copy with
        {
            Pages = [ 4 ]
        } );
        var a21 = CompareKantLabel( KantA, "A21" );
        Assert.True( a21.OneToMany.SequenceEqual( [ KantB.Id ] )
            && a21.Target( witnesses[ 1 ] ) is null
            && Rows( a21 ).SequenceEqual( [ "A21 Exact Missing Exact", "B35 Missing Exact Missing", "B36 Missing Exact Missing", "B33–36 Incomplete Exact Incomplete" ] ),
            "A passage split into B35 and B36 was not reported one-to-many: " + Describe( a21 ) );
        var a20 = CompareKantLabel( KantA, "A20" );
        Assert.True( Rows( a20 ).SequenceEqual( [ "A20 Exact Missing Exact", "B34 Conflicting Exact Conflicting", "B33–36 Incomplete Exact Incomplete" ] )
            && a20.Target( witnesses[ 0 ] ) == a20.Equivalents[ 0 ].Matches[ 0 ],
            "A correspondence the revision and the scan contradict was not reported conflicting: " + Describe( a20 ) );
        var b33 = CompareKantLabel( KantB, "B33" );
        Assert.True( b33.Equivalents.Select( equivalent => Format( equivalent.Locator ) ).SequenceEqual( [ "B33", "A19", "A19–21", "93" ] ), "A correspondence was not followed from its other side: " + Describe( b33 ) );
        Assert.True( Rows( CompareKantLabel( KantA, "A341" ) ).SequenceEqual( [ "A341 Exact Missing Missing" ] )
            && Rows( CompareKantLabel( KantB, "B274" ) ).SequenceEqual( [ "B274 Missing Exact Missing" ] ), "A passage only in one edition was matched in the other" );
        Assert.True( Rows( CompareKantLabel( KantB, "B35" ) )[ 0 ] == "B35 Missing Exact Missing", "Evidence read on another scan was used" );
        Assert.True( Rows( CompareKantLabel( KantB, "B286" ) ).SequenceEqual( [ "B286 Missing Unresolved Ambiguous" ] ), "An uncertain unplaced scan reading was not reported ambiguous" );
        Refused( () => ReferenceComparisons.Compare( library, new( "unknown", Label( "1" ) ), witnesses, ct: TestContext.Current.CancellationToken ), ReferencesErrors.ReferenceSchemeNotFound );
        Refused( () => ReferenceComparisons.Compare( library, new( KantB.Id, Label( "x" ) ), witnesses, ct: TestContext.Current.CancellationToken ), ReferencesErrors.ReferenceLabelNotInScheme );
        return;
        ReferenceComparison CompareKantLabel( ReferenceScheme scheme, string written ) => ReferenceComparisons.Compare( library, Kant( scheme, written ), witnesses, ct: TestContext.Current.CancellationToken );
        string Format( ReferenceLocator locator ) => library.FindScheme( locator.Scheme )!.Format( locator );
        string[] Rows( ReferenceComparison comparison ) => [ .. comparison.Equivalents.Select( equivalent => string.Join( " ", equivalent.Matches.Select( match => match.Status.ToString() ).Prepend( Format( equivalent.Locator ) ) ) ) ];
        string Describe( ReferenceComparison comparison ) => string.Join( "; ", Rows( comparison ) );
    }

    // Issue #609: "two/three source changes" and "No requirement for arbitrary-N diff", with #413 (independent pane roles). Protects that a
    // source's matches do not depend on which other sources are compared, so adding or removing the original or the scan changes no other
    // pane, and that at most the three project sources, each once, are compared.
    [ Fact( DisplayName = "Comparing two or three sources gives each source the same matches and refuses an empty, repeated or larger set" ) ]
    public async Task ComparedSourceSets()
    {
        var ( revision, original ) = ( await KantFirstEdition(), await KantSecondEdition() );
        var library = KantEditionSystems();
        var ( text, edition, scan ) = ( ReferenceWitness.Text( BookSide.Revision, revision ), ReferenceWitness.Text( BookSide.Original, original ), ReferenceWitness.OfScan( ComparedScan ) );
        var query = Kant( KantA, "A20" );
        ReferenceWitness[][] sets = [ [ text, edition ], [ text, edition, scan ], [ scan, edition ], [ edition ] ];
        var compared = sets.Select( set => ReferenceComparisons.Compare( library, query, set, ct: TestContext.Current.CancellationToken ) ).ToArray();
        foreach ( var witness in new[] { text, edition, scan }

        )
        {
            var seen = compared
                .Where( comparison => comparison.Witnesses.Contains( witness ) )
                .Select( comparison => string.Join( " ", comparison.Equivalents.Select( equivalent => Of( equivalent, witness ) ) ) )
                .Distinct()
                .ToArray();
            Assert.True( seen.Length == 1, $"The {witness.Kind} matches changed with the compared set: " + string.Join( " | ", seen ) );
        }

        Assert.True( compared[ 3 ].Equivalents.Length == 3
            && compared[ 3 ].Equivalents[ 1 ].Matches.Single().Status == ReferenceMatchStatus.Exact, "A single source was not matched through the correspondences" );
        ReferenceWitness[][] invalid = [ [], [ text, text ], [ text, edition, scan, ReferenceWitness.OfScan( OtherScan ) ] ];
        foreach ( var set in invalid )
        {
            try
            {
                ReferenceComparisons.Compare( library, query, set, ct: TestContext.Current.CancellationToken );
                Assert.Fail( $"{set.Length} sources were compared" );
            }
            catch ( ArgumentException )
            {
            }
        }

        return;
        static string Of( ReferenceEquivalent equivalent, ReferenceWitness witness ) => equivalent.Matches.Single( match => match.Witness == witness ) is var match ? $"{match.Status}:{match.Span}:{string.Join( ",", match.Pages )}" : "";
    }

    private static async Task<EditingSession> ComparedSession()
    {
        var session = new EditingSession( new()
        {
            Before = await KantSecondEdition(),
            After = await KantFirstEdition()
        } );
        session.ChangeReferences( session.Project.References, KantEditionSystems() );
        return session;
    }

    private static async Task<EditionComparisonChoice> CompareFirstPassage( EditingSession session )
    {
        var workbench = new EditionComparisonWorkbench( session, ComparedScan );
        var ( rows, _ ) = await workbench.CompareAsync( "A19", KantA.Id, workbench.Available, ct: TestContext.Current.CancellationToken );
        return EditionComparisonWorkbench.Targets( rows[ 0 ].Comparison, workbench.Library ) ?? throw new InvalidOperationException();
    }

    // #659, #609: exact navigation is independent per source. A pending draft must survive even when the other sources can move.
    [ Fact( DisplayName = "Edition navigation skips a draft, a hidden pane and a changed scan independently" ) ]
    public async Task ComparedPaneNavigation()
    {
        var session = await ComparedSession();
        var choice = await CompareFirstPassage( session );
        var buffer = session.Open( BookSide.Revision, KantFirst );
        var draft = buffer.Draft + "<";
        session.UpdateDraft( buffer, draft );
        List<( BookSide Side, string Text )> selections = [];
        List<int> pages = [];
        var visible = false;
        var scan = ComparedScan;
        EditionComparisonNavigation navigation = new( session,
            () => true,
            side => side == BookSide.Revision
            || visible,
            ( source, start, end ) => selections.Add( ( source.Side, source.Draft[ start .. end ] ) ),
            () => scan,
            page =>
        {
            pages.Add( page );
            return Task.CompletedTask;
        } );
        var status = await navigation.ShowAsync( choice );
        Assert.True( selections.Count == 0 && pages.SequenceEqual( [ 3 ] ) );
        Assert.True( status == string.Join( " ",
            string.Format( CultureInfo.CurrentCulture, ReferenceUiText.EditionComparisonShown, "A19", ReferenceUiText.EditionComparisonScan ),
            string.Format( CultureInfo.CurrentCulture, ReferenceUiText.EditionComparisonSourceDraft, ControlsText.Revision ),
            string.Format( CultureInfo.CurrentCulture, ReferenceUiText.EditionComparisonSourceHidden, ControlsText.Original ) ) );
        visible = true;
        scan = OtherScan;
        status = await navigation.ShowAsync( choice );
        Assert.EndsWith( string.Format( CultureInfo.CurrentCulture, ReferenceUiText.EditionComparisonSourceChanged, ReferenceUiText.EditionComparisonScan ), status, StringComparison.Ordinal );
        Assert.True( selections is [ ( BookSide.Original, var text ) ] && text.StartsWith( "Die transzendentale", StringComparison.Ordinal ) );
        Assert.True( pages.Count == 1 && buffer.Draft == draft );
    }

    // #659, #609: switching projects during asynchronous PDF navigation invalidates all remaining text targets and the success status.
    [ Fact( DisplayName = "A scan that finishes opening after the project changes cannot redirect another pane" ) ]
    public async Task SupersededScanNavigation()
    {
        var session = await ComparedSession();
        var choice = await CompareFirstPassage( session );
        var current = true;
        var selected = false;
        EditionComparisonNavigation navigation = new( session,
            () => current,
            _ => true,
            ( _, _, _ ) => selected = true,
            () => ComparedScan,
            async _ =>
        {
            await Task.Yield();
            current = false;
        } );
        var status = await navigation.ShowAsync( choice with
        {
            Matches = [ .. choice.Matches.Reverse() ]
        } );
        Assert.True( !current && !selected && status == ReferenceUiText.EditionComparisonContextChanged );
    }

    // #659, #609: only remove the correspondence the reader reviewed. A newer basis for the same pair must survive a stale row.
    [ Fact( DisplayName = "Edition comparison refuses to remove a newer confirmation under the same identity" ) ]
    public async Task StaleCorrespondenceRemoval()
    {
        var session = await ComparedSession();
        var workbench = new EditionComparisonWorkbench( session, null );
        var shown = workbench.Library.Correspondences[ 0 ];
        var updated = shown with
        {
            Provenance = shown.Provenance with
            {
                Evidence = "Revised concordance, page 19"
            }
        };
        var revised = workbench.Library with
        {
            Correspondences = workbench.Library.Correspondences.SetItem( 0, updated )
        };
        session.ChangeReferences( workbench.Library, revised );
        var history = session.HistoryCount;
        Assert.True( workbench.Remove( shown ) == ReferencesErrors.ReferenceSystemsChanged, "The stale comparison reported a successful removal" );
        Assert.True( workbench.Library == revised && session.HistoryCount == history, "A stale removal changed the revised evidence or history" );
        workbench.Remove( updated );
        Assert.True( !workbench.Library.Correspondences.Contains( updated )
            && session.HistoryCount == history + 1, "The current confirmation was not removed in one step" );
        await session.UndoAsync( ct: TestContext.Current.CancellationToken );
        Assert.True( workbench.Library == revised, "Undo lost the revised confirmation" );
    }

    // Issue #609: "Enable user-confirmed correspondences with provenance and Undo where persisted" and "read-only original preservation".
    // Protects that confirming and removing a correspondence are single Undo steps that keep pending drafts and record the edition consulted
    // and the person's basis, that pairs of one scheme, of two works, repeated in either direction or with unreadable labels are refused,
    // that an original coordinate is anchored only in the committed original without changing a byte of it, and that removing the original
    // unplaces its coordinates while the revision's stay.
    [ Fact( DisplayName = "Confirmed correspondences are single Undo steps with provenance, keep the original read-only and refuse invalid pairs" ) ]
    public async Task CorrespondenceEditing()
    {
        var session = new EditingSession( new()
        {
            Before = await KantSecondEdition(),
            After = await KantFirstEdition()
        } );
        var bytes = session.Project.Before!.OriginalContent.ToArray();
        var defined = KantEditionSystems() with
        {
            Correspondences = []
        };
        session.ChangeReferences( session.Project.References, defined );
        Assert.True( session.Project.Before.OriginalContent.SequenceEqual( bytes )
            && session.Project.Before.GetDocumentSource( KantSecond ) == ( await KantSecondEdition() ).GetDocumentSource( KantSecond ), "Anchoring coordinates in the original changed it" );
        var buffer = session.Open( BookSide.Revision, KantFirst );
        var draft = buffer.Draft.Replace( "Vernunft.", "Vernunft!", StringComparison.Ordinal );
        session.UpdateDraft( buffer, draft );
        var ( confirmed, id ) = ReferenceCorrespondences.Confirm( defined, Kant( KantA, "A19" ), Kant( KantB, "B33" ), "kant-kdrv-1787", "  " + ConcordanceBasis + " " );
        session.ChangeReferences( defined, confirmed );
        var recorded = session.Project.References.Correspondences.Single();
        Assert.True( session.HistoryCount == 2
            && buffer is { Modified: true }
            && buffer.Draft == draft
            && recorded.Id == id
            && recorded.Provenance == new ReferenceProvenance( ReferenceCertainty.Verified )
            {
                Source = "kant-kdrv-1787",
                Evidence = ConcordanceBasis
            },
            "Confirming a correspondence was not one step with its provenance that keeps the draft" );
        Refused( () => ReferenceCorrespondences.Confirm( confirmed, Kant( KantB, "B33" ), Kant( KantA, "A19" ) ), ReferencesErrors.ReferenceCorrespondenceExists );
        Refused( () => ReferenceCorrespondences.Confirm( confirmed, Kant( KantB, "B33" ), Kant( KantB, "B34" ) ), ReferencesErrors.ReferenceCorrespondenceSameScheme );
        Refused( () => ReferenceCorrespondences.Confirm( confirmed with
        {
            Works = [ .. confirmed.Works, new( "plato-republic", "Πολιτεία" ) ],
            Schemes = [ .. confirmed.Schemes, Stephanus ]
        },
            Kant( KantB, "B33" ),
            new( Stephanus.Id, Label( "514", "a" ) ) ),
            ReferencesErrors.ReferenceCorrespondenceOtherWork );
        Refused( () => ReferenceCorrespondences.Confirm( confirmed, Kant( KantB, "B33" ), new( KantA.Id, Label( "x" ) ) ), ReferencesErrors.ReferenceLabelNotInScheme );
        Refused( () => ReferenceCorrespondences.Remove( defined, id ), ReferencesErrors.ReferenceSystemsChanged );
        Assert.True( session.HistoryCount == 2, "A refused correspondence created a transaction" );
        session.ChangeReferences( confirmed, ReferenceCorrespondences.Remove( confirmed, id ) );
        Assert.True( session.HistoryCount == 3 && session.Project.References.Correspondences.IsEmpty, "Removing a correspondence was not one step" );
        await session.UndoAsync( ct: TestContext.Current.CancellationToken );
        Assert.True( session.Project.References == confirmed && buffer.Draft == draft, "Undo did not restore the removed correspondence" );
        await session.UndoAsync( ct: TestContext.Current.CancellationToken );
        Assert.True( session.Project.References == defined, "Undo did not remove the confirmed correspondence" );
        await session.RedoAsync( ct: TestContext.Current.CancellationToken );
        Assert.True( session.Project.References == confirmed, "Redo did not restore the confirmed correspondence" );
        // An original anchor must resolve in the committed original, never in the revision.
        var current = session.Project.References;
        Refused( () => session.ChangeReferences( current, current with
        {
            Coordinates = [ .. current.Coordinates, Coordinate( KantB, Label( "35" ), KantFirst, "p4", "Von den Paralogismen" ) with
        {
            Side = BookSide.Original
        } ]
        } ),
            ReferencesErrors.ReferenceAnchorChanged );
        session.RemoveBook( BookSide.Original );
        Assert.True( session.Project.References.Coordinates.Where( coordinate => coordinate.Side == BookSide.Original ).All( coordinate => coordinate.Anchor is null )
            && session.Project.References.Coordinates.Where( coordinate => coordinate.Side == BookSide.Revision ).All( coordinate => coordinate.Anchor is not null )
            && session.Project.References.Correspondences.Length == 1,
            "Removing the original did not unplace only its coordinates" );
    }

    // Issue #609: "user-confirmed correspondences ... where persisted", with the AGENTS.md rule that a format change raises the version
    // and reads the previous ones. Protects that sides and correspondences are written in version 3 and reopen byte for byte, that version
    // 2 (#607) and version 1 (#606) entries open as version 3 with every coordinate on the revision and no correspondence, and that an
    // earlier entry that writes a side or correspondences is refused instead of being adopted. Issue #686 (runner decision of 2026-12-18,
    // source identifiers in version 4) raised the current version: the sides and correspondences are now written in version 4, a version 3
    // entry migrates like versions 2 and 1, and the refused-member check names the current version instead of the literal 3. Every #609
    // assertion is kept.
    [ Fact( DisplayName = "Sides and correspondences survive save and reopen in the current version, versions 1 to 3 migrate, and later members in them are refused" ) ]
    public async Task CorrespondencePersistence()
    {
        var project = new ReviewProject
        {
            Before = await KantSecondEdition(),
            After = await KantFirstEdition()
        };
        var session = new EditingSession( project );
        var library = KantEditionSystems();
        var directory = Directory.CreateTempSubdirectory( "bookproof-correspondences-" ).FullName;
        try
        {
            var json = await DeterministicReferenceEntry( session, directory, library );
            using var exported = JsonDocument.Parse( json );
            Assert.True( exported.RootElement.GetProperty( "schemaVersion" ).GetInt32() == ReferenceSystemLibrary.CurrentVersion
                && json.Contains( "\"side\": \"Original\"", StringComparison.Ordinal )
                && json.Contains( $"\"evidence\": \"{ConcordanceBasis}\"", StringComparison.Ordinal ),
                "Sides and correspondences were not written in the current version" );
            // Entries of #607 and #606: the same coordinates, all on the revision, without correspondences.
            var revisionOnly = library with
            {
                Coordinates = [ .. library.Coordinates.Where( coordinate => coordinate.Side == BookSide.Revision ) ],
                Correspondences = []
            };
            session.ChangeReferences( project.References, revisionOnly );
            var legacy = Path.Combine( directory, "legacy" + ReviewProject.FileExtension );
            await project.SaveAsync( legacy, cancellationToken: TestContext.Current.CancellationToken );
            var current = await ReadReferenceEntry( legacy );
            foreach ( var version in new[] { ReferenceSystemLibrary.ProvenanceVersion, ReferenceSystemLibrary.FirstVersion }

            )
            {
                var earlier = version == ReferenceSystemLibrary.FirstVersion ? revisionOnly with
                {
                    Coordinates = [ .. revisionOnly.Coordinates.Select( coordinate => coordinate with
                    {
                        Provenance = null
                    } ) ]
                }

                : revisionOnly;
                session.ChangeReferences( project.References, earlier );
                await project.SaveAsync( legacy, cancellationToken: TestContext.Current.CancellationToken );
                await WriteReferenceEntry( legacy, EarlierReferenceEntry( await ReadReferenceEntry( legacy ), version ) );
                var migrated = await ReviewProject.LoadAsync( legacy, cancellationToken: TestContext.Current.CancellationToken );
                Assert.True( migrated.References == earlier
                    && migrated.References.SchemaVersion == ReferenceSystemLibrary.CurrentVersion, $"A version {version} entry did not migrate unchanged" );
            }

            await RefusedReferenceEntries( legacy,
                current,
                [ ( current.Replace( $"\"schemaVersion\": {ReferenceSystemLibrary.CurrentVersion}", "\"schemaVersion\": 2", StringComparison.Ordinal ), ReferencesErrors.InvalidReferenceSystems ),
                    ( Regex.Replace( EarlierReferenceEntry( current, ReferenceSystemLibrary.ProvenanceVersion ), "\\n}$", ",\n  \"correspondences\": []\n}" ), ReferencesErrors.InvalidReferenceSystems ),
                    ( current.Replace( "\"side\": \"Revision\"", "\"side\": \"Margin\"", StringComparison.Ordinal ), ErrorText.Format( ReferencesErrors.MalformedReferenceSystems, "$" ) ),
                    ( json.Replace( "\"certainty\": \"Verified\"", "\"certainty\": \"Observed\"", StringComparison.Ordinal ), ReferencesErrors.InvalidReferenceSystems ) ] );
        }
        finally
        {
            Directory.Delete( directory, true );
        }
    }

    // Shared by the #607 provenance and #609 correspondence persistence tests: one owner for saving a project, reopening it with the same
    // library, saving the reopened project again and comparing the entries both wrote, required by the duplicate-code gate
    // (scripts/check_clones.py) once #609 repeated the #607 steps. The checks are those both tests made before: the entry states the
    // current version and the reopened project writes the same bytes.
    private static async Task<string> DeterministicReferenceEntry( EditingSession session, string directory, ReferenceSystemLibrary library )
    {
        session.ChangeReferences( session.Project.References, library );
        var ( first, saved ) = await SavedAndReopened( session.Project, directory, "first", library );
        var second = Path.Combine( directory, "second" + ReviewProject.FileExtension );
        await saved.SaveAsync( second, cancellationToken: TestContext.Current.CancellationToken );
        var json = await ReadReferenceEntry( first );
        Assert.True( json == await ReadReferenceEntry( second )
            && json.Contains( $"\"schemaVersion\": {ReferenceSystemLibrary.CurrentVersion}", StringComparison.Ordinal ), "The reference systems were not written in the current version with deterministic bytes" );
        return json;
    }

    /// <summary>A current reference entry rewritten as an earlier version: without the coordinates' sides and the correspondences.</summary>
    private static string EarlierReferenceEntry( string json, int version )
    {
        var earlier = Regex.Replace( json, ",\\s*\"side\": \"Revision\"", "" );
        earlier = Regex.Replace( earlier, ",\\s*\"correspondences\": \\[\\s*\\]", "" );
        return earlier.Replace( $"\"schemaVersion\": {ReferenceSystemLibrary.CurrentVersion}", $"\"schemaVersion\": {version}", StringComparison.Ordinal );
    }

    private static ReferenceMatchStatus[] Statuses( ReferenceComparison comparison ) => [ .. comparison.Equivalents[ 0 ].Matches.Select( match => match.Status ) ];
}
