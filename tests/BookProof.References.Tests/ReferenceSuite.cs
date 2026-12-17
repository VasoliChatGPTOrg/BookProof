using System.Globalization;
using Vipl.BookProof.Catalog.TestFixtures;
using Vipl.BookProof.TestFixtures;
using Xunit;

namespace Vipl.BookProof.References.Tests;

// #659 and #644. CSL, style catalog, insertion, notes, refresh and bibliography generation moved here from Core.
public sealed partial class ReferenceSuite : BookFixtureSuite
{
    // #388, #392 and #394. Undo must restore the exact ordered associations, or the full library for a refresh.
    private static async Task UndoAssociationsAsync( EditingSession session, CitationLibrary expected )
    {
        await session.UndoAsync( ct: TestContext.Current.CancellationToken );
        Assert.Equal<CitationOccurrence>( expected.Occurrences, session.Project.Citations.Occurrences );
    }

    private static async Task UndoLibraryChangeAsync( EditingSession session, CitationLibrary expected )
    {
        await session.UndoAsync( ct: TestContext.Current.CancellationToken );
        Assert.True( session.Project.Citations.HasSameContent( expected ) );
    }

    private static async Task UndoRefreshAsync( EditingSession session, CitationLibrary expected, Dictionary<string, string> sources )
    {
        await UndoLibraryChangeAsync( session, expected );
        Assert.True( SameSources( session.Project.After!, sources ) );
    }

    // #392. Resolve the persisted style using the reopened project for both packaged and imported styles.
    private static async Task<( ReviewProject Project, CitationStyleResolution Resolution )> ReopenStyleAsync( ReviewProject project )
    {
        var reopened = await SavedAndReopened( project );
        return ( reopened, CitationStyleCatalog.Resolve( reopened.Citations, ct: TestContext.Current.CancellationToken ) );
    }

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
    // #667 routes the #521, #653 and #659 runtime checks to the owner of the packaged resources.
    [ Fact( DisplayName = "References translates every interface template in both Serbian scripts" ) ]
    public async Task SerbianCatalog()
    {
        await SerbianCatalogChecks.Verify( ReferenceUiText.Resources );
    }

    // #659 and #521: a package consumer without Studio or Zotero can read the offline import labels.
    [ Fact( DisplayName = "References ships the project import destination in both Serbian scripts" ) ]
    public void ImportLabels()
    {
        const string key = nameof( ReferenceUiText.ReferenceImportProject );
        Assert.Equal( "Biblioteka projekta", ReferenceUiText.Resources.GetString( key, CultureInfo.GetCultureInfo( "sr-Latn" ) ) );
        Assert.Equal( "Библиотека пројекта", ReferenceUiText.Resources.GetString( key, CultureInfo.GetCultureInfo( "sr-Cyrl" ) ) );
    }

    [ Fact( DisplayName = "Bibliographic file import maps Unicode, metadata and identifiers in each format" ) ]
    public void BibliographicFormats()
    {
        var bib = ParseReferences( "works.bib", BibImportFixture ).Preview( new(), ct: TestContext.Current.CancellationToken );
        var ris = ParseReferences( "works.ris", RisImportFixture ).Preview( new(), ct: TestContext.Current.CancellationToken );
        var csl = ParseReferences( "works.json", CslImportFixture ).Preview( new(), ct: TestContext.Current.CancellationToken );
        var b = bib.Added.Single();
        var r = ris.Added.Single();
        var c = csl.Added.Single();
        Assert.True( bib is { Invalid: 1, Conflicts: 2 } && ris.Invalid == 1 && csl.Invalid == 1 );
        Assert.True( b.Key == new BibliographicKey( "bibtex", "fixture", "ana" ) && b.Metadata.Date == "2024-02-03" );
        Assert.True( b.Metadata is { Title: """Čitanje „sa znacima“ i "navodnicima" 📖""", Container: "Čitanje" } );
        Assert.True( b.Metadata.Creators.SequenceEqual( [ new( "author", "Žić", "Ana" ), new( "author", Literal: "Institut za jezik, Beograd" ) ] ) );
        Assert.True( r.Key.Item == "doi:10.1234/read" && r.Metadata is { Date: "2024/02/03", Container: "Zbornik" } );
        Assert.True( r.Metadata.Language == "sr-Latn" && r.Metadata.Creators[ 1 ] == new BibliographicCreator( "editor", Literal: "Institut" ) );
        Assert.True( c.Key.Item == "17" && c.Metadata is { Date: "2024-02-03/2024-03-05", Container: "Зборник" } );
        Assert.True( c.Metadata.Language == "sr-Cyrl" && c.Metadata.Creators[ 1 ] == new BibliographicCreator( "translator", Literal: "Институт" ) );
        foreach ( var item in new[] { b, r, c }

        )
        {
            Assert.True( item.Metadata is { Edition: "2", Doi: "10.1234/read", Isbn: "9780306406157", Issn: "2049-3630" } );
        }
    }

    [ Fact( DisplayName = "Import rejects malformed data and deduplicates only matching scoped identities" ) ]
    public void MalformedData()
    {
        Assert.True( Throws<InvalidDataException>( () => ParseReferences( "works.json", "[{" ) ), "Malformed JSON was accepted" );
        Assert.True( Throws<InvalidDataException>( () => ReferenceImport.Parse( "works.bib", "fixture", new byte[] { 0xff }, ct: TestContext.Current.CancellationToken ) ), "Invalid UTF-8 was accepted" );
        Assert.Equal( 1, ParseReferences( "works.bib", "Garbage" ).Invalid );
        Assert.Equal( 1, ParseReferences( "works.ris", "TI  - No record" ).Invalid );
        var imported = ParseReferences( "works.json", CslImportFixture );
        var existing = imported.Preview( new(), ct: TestContext.Current.CancellationToken ).Apply( new() );
        var repeated = ParseReferences( "works.json", CslImportFixture ).Preview( existing, ct: TestContext.Current.CancellationToken );
        Assert.True( repeated is { Duplicates: 1, Conflicts: 0, Added.IsEmpty: true } );
        var changed = ParseReferences( "works.json", CslImportFixture.Replace( "Читање", "Ново", StringComparison.Ordinal ) ).Preview( existing, ct: TestContext.Current.CancellationToken );
        Assert.True( changed is { Conflicts: 1, Duplicates: 0 } && changed.Apply( existing ).HasSameContent( existing ) );
        Assert.Single( ReferenceImport.Parse( "works.json", "other", Encoding.UTF8.GetBytes( CslImportFixture ), ct: TestContext.Current.CancellationToken ).Preview( existing, ct: TestContext.Current.CancellationToken ).Added );
    }

    [ Fact( DisplayName = "Imported snapshots support a linked offline citation without altering book content" ) ]
    public async Task ImportedSnapshots()
    {
        var revision = await CitationBook();
        var project = new ReviewProject
        {
            After = revision
        };
        var session = new EditingSession( project );
        var empty = project.Citations;
        var imported = ParseReferences( "works.json", CslImportFixture ).Preview( empty, ct: TestContext.Current.CancellationToken ).Apply( empty );
        session.ChangeCitations( empty, imported );
        var before = revision.GetDocumentSource( CitationChapter );
        var anchor = new CitationAnchor( CitationChapter, "ref", CitationQuote, CitationLead.Length );
        var item = imported.Items.Single();
        session.ChangeCitations( imported, imported with
        {
            Occurrences = [ new( Guid.NewGuid(), CitationOwnership.LinkedExisting, anchor, [ new( item.Key ) ] ) ]
        } );
        Assert.Equal( CitationAnchorStatus.Resolved, CitationAnchors.Resolve( revision, anchor ).Status );
        Assert.True( revision.GetDocumentSource( CitationChapter ) == before && session.HistoryCount == 2 );
        await session.UndoAsync( ct: TestContext.Current.CancellationToken );
        Assert.True( project.Citations.Items.Single() == item && project.Citations.Occurrences.IsEmpty );
    }

    // #386, #659: cancellation during file selection or preview must leave the library untouched.
    [ Fact( DisplayName = "Cancelled imports and previews preserve the saved library" ) ]
    public void CancelledImports()
    {
        var library = ParseReferences( "works.json", CslImportFixture ).Preview( new(), ct: TestContext.Current.CancellationToken ).Apply( new() );
        var snapshot = library with
        {
        };
        var import = ParseReferences( "works.ris", RisImportFixture );
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        Assert.True( Throws<OperationCanceledException>( () => ReferenceImport.Parse( "works.ris", "fixture", Encoding.UTF8.GetBytes( RisImportFixture ), cancellation.Token ) ) );
        Assert.True( Throws<OperationCanceledException>( () => import.Preview( library, cancellation.Token ) ) );
        Assert.True( library.HasSameContent( snapshot ), "Cancelling import changed the destination" );
    }

    private static CitationStyleChoice BundledStyle( string id, string? locale = null ) => new( CitationStyleCatalog.Bundled.Single( option => option.Id == id ), locale );

    private static ReferenceImport ParseReferences( string name, string text ) => ReferenceImport.Parse( name, "fixture", Encoding.UTF8.GetBytes( text ), ct: TestContext.Current.CancellationToken );
}
