namespace Vipl.BookProof.Tests;

internal sealed partial class CoreSuite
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

    private async Task ReferenceImportChecks()
    {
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
            } ).ConfigureAwait( false );
        await Test( "Import rejects malformed data and deduplicates only matching scoped identities",
            () =>
            {
                SourceRejected( () => ParseReferences( "works.json", "[{" ) );
                SourceRejected( () => ReferenceImport.Parse( "works.bib", "fixture", new byte[] { 0xff } ) );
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
            } ).ConfigureAwait( false );
        await Test( "Imported snapshots support a linked offline citation without altering book content",
            async () =>
            {
                var revision = await CitationBook().ConfigureAwait( false );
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
                await session.UndoAsync().ConfigureAwait( false );
                Check( project.Citations.Items.Single() == item && project.Citations.Occurrences.IsEmpty );
            } ).ConfigureAwait( false );
        // Issue #500 (TD-53): citation records keep creators, cited items, references and clusters in immutable arrays, whose own
        // equality compares array identity. The records compare and hash those arrays by content, so a record built again from
        // equal parts equals the first one, and reordering or changing one element makes them differ.
        await Test( "Citation records with equal creators, cited items, references and clusters in the same order are equal and hash alike",
            () =>
            {
                var key = new BibliographicKey( "csl", "fixture", "17" );
                var anchor = new CitationAnchor( CitationChapter, "ref", CitationQuote, CitationLead.Length );
                var id = Guid.NewGuid();

                CheckContent( Item( "Žić", "Institut" ), Item( "Žić", "Institut" ), Item( "Institut", "Žić" ) );
                CheckContent( Cluster( "1", "2" ), Cluster( "1", "2" ), Cluster( "1", "3" ) );
                CheckContent( Library( Item( "Žić" ), Cluster( "1" ) ), Library( Item( "Žić" ), Cluster( "1" ) ), Library( Item( "Žić" ), Cluster( "2" ) ) );
                var first = Unset();
                var second = Unset();
                Check( first.Equals( second ) && first.GetHashCode() == second.GetHashCode() && !first.Equals( new BibliographicMetadata() ),
                    "An unset creator list did not equal only another unset list" );
                return Task.CompletedTask;

                BibliographicItem Item( params string[] families ) => new( key, new BibliographicMetadata
                {
                    Title = "Čitanje",
                    Creators = [ .. families.Select( family => new BibliographicCreator( "author", family ) ) ]
                } );

                CitationOccurrence Cluster( params string[] pages ) =>
                    new( id, CitationOwnership.LinkedExisting, anchor, [ .. pages.Select( page => new CitationItem( key, "page", page ) ) ] );

                CitationLibrary Library( BibliographicItem item, CitationOccurrence cluster ) => new()
                {
                    Items = [ item ],
                    Occurrences = [ cluster ]
                };

                void CheckContent<T>( T original, T copy, T changed ) where T : IEquatable<T>
                {
                    Check( original.Equals( copy ) && original.GetHashCode() == copy.GetHashCode(), "A record differs from its copy with equal arrays: " + original );
                    Check( !original.Equals( changed ), "A changed array element left the record equal: " + changed );
                }

                BibliographicMetadata Unset() => new()
                {
                    Creators = default
                };
            } ).ConfigureAwait( false );
    }

    private static ReferenceImport ParseReferences( string name, string text ) =>
        ReferenceImport.Parse( name, "fixture", Encoding.UTF8.GetBytes( text ) );
}
