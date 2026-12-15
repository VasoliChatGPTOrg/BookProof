using System.Globalization;
using Vipl.BookProof.Catalog.TestFixtures;
using Vipl.BookProof.TestFixtures;

namespace Vipl.BookProof.References.Tests;

internal sealed partial class ReferenceSuite : BookFixtureSuite
{
    private const string BibImportFixture = """
        @string{journal = "Čitanje"}
        @article{duplicate, title = {First}}
        @article{duplicate, title = {Second}}
        @book{broken, title = {Unterminated
        @article{ana,
            author = {Žić, Ana and {Institut za jezik, Beograd}},
            title = "Čitanje {„sa znacima“ i "navodnicima"}" # " 📖",
            journal = journal, year = 2024, month = feb, day = 3,
            edition = {2}, language = {sr-Latn}, doi = {10.1234/read},
            isbn = {9780306406157}, issn = {2049-3630}
        }
        """;

    private const string RisImportFixture = """
        TY  - JOUR
        TI  - Čitanje
        AU  - Žić, Ana
        ED  - Institut
        PY  - 2024/02/03
        ET  - 2
        DO  - 10.1234/read
        SN  - 9780306406157
        SN  - 2049-3630
        LA  - sr-Latn
        JO  - Zbornik
        ER  -
        TY  - BOOK
        TI  - Incomplete
        """;

    private const string CslImportFixture = """
        [
          {"id":17,"type":"article-journal","title":"Читање 📖","edition":2,"DOI":"10.1234/read",
           "ISBN":"9780306406157","ISSN":"2049-3630","language":"sr-Cyrl","container-title":"Зборник",
           "issued":{"date-parts":[[2024,2,3],[2024,3,5]]},"author":[{"family":"Жић","given":"Ана"}],
           "translator":[{"literal":"Институт"}]},
          {"title":"Missing ID"}
        ]
        """;

    // #386, #659: exercise all three formats, malformed input, identity conflicts and offline Undo
    // against the References package with only the document model and shared book fixtures.
    internal async Task<int> RunAsync()
    {
        await ReferenceCommandChecks();
        // #667 routes the #521, #653 and #659 runtime checks to the owner of the packaged resources.
        await Test( "References translates every interface template in both Serbian scripts", () => SerbianCatalogChecks.Verify( ReferenceUiText.Resources ) );

        // #659 and #521: a package consumer without Studio or Zotero can read the offline import labels.
        await Test( "References ships the project import destination in both Serbian scripts",
            () =>
        {
            const string key = nameof( ReferenceUiText.ReferenceImportProject );
            Check( ReferenceUiText.Resources.GetString( key, CultureInfo.GetCultureInfo( "sr-Latn" ) ) == "Biblioteka projekta" );
            Check( ReferenceUiText.Resources.GetString( key, CultureInfo.GetCultureInfo( "sr-Cyrl" ) ) == "Библиотека пројекта" );
            return Task.CompletedTask;
        } );

        await Test( "Bibliographic file import maps Unicode, metadata and identifiers in each format",
            () =>
            {
                var bib = ParseReferences( "works.bib", BibImportFixture ).Preview( new() );
                var ris = ParseReferences( "works.ris", RisImportFixture ).Preview( new() );
                var csl = ParseReferences( "works.json", CslImportFixture ).Preview( new() );
                var b = bib.Added.Single();
                var r = ris.Added.Single();
                var c = csl.Added.Single();
                Check( bib is { Invalid: 1, Conflicts: 2 } && ris.Invalid == 1 && csl.Invalid == 1 );
                Check( b.Key == new BibliographicKey( "bibtex", "fixture", "ana" ) && b.Metadata.Date == "2024-02-03" );
                Check( b.Metadata is { Title: """Čitanje „sa znacima“ i "navodnicima" 📖""", Container: "Čitanje" } );
                Check( b.Metadata.Creators.SequenceEqual( [ new( "author", "Žić", "Ana" ), new( "author", Literal: "Institut za jezik, Beograd" ) ] ) );
                Check( r.Key.Item == "doi:10.1234/read" && r.Metadata is { Date: "2024/02/03", Container: "Zbornik" } );
                Check( r.Metadata.Language == "sr-Latn" && r.Metadata.Creators[ 1 ] == new BibliographicCreator( "editor", Literal: "Institut" ) );
                Check( c.Key.Item == "17" && c.Metadata is { Date: "2024-02-03/2024-03-05", Container: "Зборник" } );
                Check( c.Metadata.Language == "sr-Cyrl" && c.Metadata.Creators[ 1 ] == new BibliographicCreator( "translator", Literal: "Институт" ) );
                foreach ( var item in new[] { b, r, c } )
                {
                    Check( item.Metadata is { Edition: "2", Doi: "10.1234/read", Isbn: "9780306406157", Issn: "2049-3630" } );
                }
                return Task.CompletedTask;
            } );
        await Test( "Import rejects malformed data and deduplicates only matching scoped identities",
            () =>
            {
                Check( Throws<InvalidDataException>( () => ParseReferences( "works.json", "[{" ) ), "Malformed JSON was accepted" );
                Check( Throws<InvalidDataException>( () => ReferenceImport.Parse( "works.bib", "fixture", new byte[] { 0xff } ) ), "Invalid UTF-8 was accepted" );
                Check( ParseReferences( "works.bib", "Garbage" ).Invalid == 1 );
                Check( ParseReferences( "works.ris", "TI  - No record" ).Invalid == 1 );
                var imported = ParseReferences( "works.json", CslImportFixture );
                var existing = imported.Preview( new() ).Apply( new() );
                var repeated = ParseReferences( "works.json", CslImportFixture ).Preview( existing );
                Check( repeated is { Duplicates: 1, Conflicts: 0, Added.IsEmpty: true } );
                var changed = ParseReferences( "works.json", CslImportFixture.Replace( "Читање", "Ново", StringComparison.Ordinal ) ).Preview( existing );
                Check( changed is { Conflicts: 1, Duplicates: 0 } && changed.Apply( existing ).HasSameContent( existing ) );
                Check( ReferenceImport.Parse( "works.json", "other", Encoding.UTF8.GetBytes( CslImportFixture ) ).Preview( existing ).Added.Length == 1 );
                return Task.CompletedTask;
            } );
        await Test( "Imported snapshots support a linked offline citation without altering book content",
            async () =>
            {
                var revision = await CitationBook();
                var project = new ReviewProject
                {
                    After = revision
                };
                var session = new EditingSession( project );
                var empty = project.Citations;
                var imported = ParseReferences( "works.json", CslImportFixture ).Preview( empty ).Apply( empty );
                session.ChangeCitations( empty, imported );
                var before = revision.GetDocumentSource( CitationChapter );
                var anchor = new CitationAnchor( CitationChapter, "ref", CitationQuote, CitationLead.Length );
                var item = imported.Items.Single();
                session.ChangeCitations( imported, imported with
                {
                    Occurrences = [ new( Guid.NewGuid(), CitationOwnership.LinkedExisting, anchor, [ new( item.Key ) ] ) ]
                } );
                Check( CitationAnchors.Resolve( revision, anchor ).Status == CitationAnchorStatus.Resolved );
                Check( revision.GetDocumentSource( CitationChapter ) == before && session.HistoryCount == 2 );
                await session.UndoAsync();
                Check( project.Citations.Items.Single() == item && project.Citations.Occurrences.IsEmpty );
            } );

        // #386, #659: cancellation during file selection or preview must leave the library untouched.
        await Test( "Cancelled imports and previews preserve the saved library",
            () =>
        {
            var library = ParseReferences( "works.json", CslImportFixture ).Preview( new() ).Apply( new() );
            var snapshot = library with
            {
            };
            var import = ParseReferences( "works.ris", RisImportFixture );
            using var cancellation = new CancellationTokenSource();
            cancellation.Cancel();
            Check( Throws<OperationCanceledException>( () => ReferenceImport.Parse( "works.ris", "fixture", Encoding.UTF8.GetBytes( RisImportFixture ), cancellation.Token ) ) );
            Check( Throws<OperationCanceledException>( () => import.Preview( library, cancellation.Token ) ) );
            Check( library.HasSameContent( snapshot ), "Cancelling import changed the destination" );
            return Task.CompletedTask;
        } );
        await LocalLibraryChecks();
        await ImportPlanChecks();
        await CitationEditingChecks();
        // #659 and #394: command preview and confirmation are bound to the starting editor and library.
        await Test( "Citation refresh refuses a switched session a read-only target and cancellation during preview", RefreshContext );
        await Test( "Offline citation refresh rechecks the library applies once and undoes generated text", RefreshApplication );
        await Test( "A cancelled library search cannot replace the latest offline results", CancelledLibraryRead );
        await CitationStyleChecks();
        await BibliographyChecks();
        await ReferenceUsageChecks();
        await Test( "Reference rows translate known locator labels and preserve unfamiliar terms", ReferenceLabels );
        await Test( "Used sources selects only an unchanged citation range within a pending draft", UsageDraftSelection );
        await Test( "Used sources does not publish a selection to a replacement session", RetiredUsageSelection );
        await RepeatedCitationLocations();
        await ReferenceCaptureChecks();
        await ReferenceNavigationChecks();
        await ReferenceComparisonChecks();
        await CoordinateWorkbenchChecks();

        // The citation engine's checks came from the Core suite with the engine itself (#659, owner direction of 2026-12-15
        // under #644): the CSL processor, style catalog, insertion, notes, refresh and bibliography generation. Their
        // assertions are unchanged.
        await CitationInsertionChecks();
        await CslProcessorChecks();
        await CslDisambiguationChecks();
        await CitationStyleCatalogChecks();
        await BibliographyGenerationChecks();
        await BibliographySettingsChecks();
        await CitationRefreshPlanChecks();
        await CitationNoteChecks();
        return Complete();
    }

    private static CitationStyleChoice BundledStyle( string id, string? locale = null ) =>
        new( CitationStyleCatalog.Bundled.Single( option => option.Id == id ), locale );

    private static ReferenceImport ParseReferences( string name, string text ) =>
        ReferenceImport.Parse( name, "fixture", Encoding.UTF8.GetBytes( text ) );
}
