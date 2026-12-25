using System.Text.Json.Nodes;
using Vipl.BookProof.Core.Localization;
using Vipl.BookProof.References.Localization;
using Xunit;

namespace Vipl.BookProof.References.Tests;

// Issue #428, pillar 4 ("generate bibliographies in appropriate citation styles") and representative scenario 4. A record kept no publisher, place,
// volume, issue, pages, series or address, so every bibliography left them out although the source stated them.
public sealed partial class ReferenceSuite
{
    private static readonly BibliographicMetadata PublishedArticle = new()
    {
        Type = "article-journal",
        Title = "Raum und Zeit",
        Container = "Kant-Studien",
        Date = "1904",
        Volume = "9",
        Issue = "2",
        Pages = "12-34",
        Url = "https://example.org/raum",
        AccessDate = "2024-01-02",
        Creators = [ new( "author", "Cassirer", "Ernst" ) ]
    };

    // Each format names the details in its own way; the record must state the same.
    [ Theory( DisplayName = "A bibliographic file gives a record its publisher, place, volume, issue, pages, series and address" ) ]
    [ InlineData( "works.bib", "@incollection{k,title={T},publisher={Meiner},address={Hamburg},volume=3,series={Philosophische Bibliothek},number={505},pages={12--34},url={https://example.org/},urldate={2024-01-02}}" ) ]
    [ InlineData( "works.ris", "TY  - CHAP\nID  - k\nTI  - T\nPB  - Meiner\nCY  - Hamburg\nVL  - 3\nT3  - Philosophische Bibliothek\nM1  - 505\nSP  - 12\nEP  - 34\nUR  - https://example.org/\nY2  - 2024-01-02\nER  - \n" ) ]
    [ InlineData( "works.json", """[{"id":"k","type":"chapter","title":"T","publisher":"Meiner","publisher-place":"Hamburg","volume":3,"collection-title":"Philosophische Bibliothek","collection-number":505,"page":"12-34","URL":"https://example.org/","accessed":{"date-parts":[[2024,1,2]]}}]""" ) ]
    public void FilesGivePublicationDetails( string file, string content )
    {
        var metadata = ParseReferences( file, content ).Items.Single().Metadata;
        Assert.True( metadata is
        {
            Publisher: "Meiner", PublisherPlace: "Hamburg", Volume: "3", Issue: null, Pages: "12-34", Series: "Philosophische Bibliothek", SeriesNumber: "505",
            Url: "https://example.org/", AccessDate: "2024-01-02"
        },
            metadata.ToString() );
    }

    // The bundled styles render the details; an article shows its volume, issue and pages and a book its place and publisher.
    [ Fact( DisplayName = "The bundled styles write volume, issue, pages, place and publisher into the bibliography" ) ]
    public void StylesRenderPublicationDetails()
    {
        var token = TestContext.Current.CancellationToken;
        BibliographicItem article = new( new( "zotero", "user:1", "A" ), PublishedArticle );
        BibliographicItem book = new( new( "zotero", "user:1", "B" ),
            new()
            {
                Type = "book",
                Title = "Kritik der reinen Vernunft",
                Date = "1781",
                Publisher = "Hartknoch",
                PublisherPlace = "Riga",
                Creators = [ new( "author", "Kant", "Immanuel" ) ]
            } );
        var chicago = Entries( ChicagoNotesStyleId );
        Assert.Contains( "Kant-Studien 9, no. 2 (1904): 12–34. https://example.org/raum.", chicago, StringComparison.Ordinal );
        Assert.Contains( "Hartknoch, 1781.", chicago, StringComparison.Ordinal );
        // The 18th edition of Chicago no longer names the place of a publisher; IEEE does.
        Assert.Contains( "Riga: Hartknoch, 1781.", Entries( "http://www.zotero.org/styles/ieee" ), StringComparison.Ordinal );
        var apa = Entries( "http://www.zotero.org/styles/apa" );
        Assert.Contains( "Kant-Studien, 9(2), 12–34. https://example.org/raum", apa, StringComparison.Ordinal );
        Assert.Contains( "Hartknoch.", apa, StringComparison.Ordinal );
        return;

        string Entries( string style )
        {
            var scope = CitationScope.Select( new()
            {
                Items = [ article, book ]
            }, [], [ article.Key, book.Key ], 0 );
            return BibliographyGeneration.Prepare( scope, new( CitationStyleCatalog.Bundled.Single( option => option.Id == style ), "en-US" ), "Works", ct: token ).Entries.Aggregate( "", ( text, entry ) => text + entry.Text + "\n" );
        }
    }

    // The rule of #673 for this format: a project that needs nothing new is written as before, one with the details states version 2, which an older
    // build refuses, and a file with a member or version unknown here is refused instead of losing it at the next save.
    [ Fact( DisplayName = "A citation library states version 2 only for publication details, and unknown versions and members are refused, not dropped" ) ]
    public async Task PublicationDetailsRaiseTheVersion()
    {
        var project = new ReviewProject
        {
            After = await CitationBook()
        };
        var session = new EditingSession( project );
        var older = CitationRecords();
        session.ChangeCitations( project.Citations, older );
        await WithTemporaryProjectAsync( async path =>
        {
            await project.SaveAsync( path, TestContext.Current.CancellationToken );
            JsonObject? plain = null;
            RewriteProjectManifest( path, manifest => plain = manifest[ "Citations" ]!.DeepClone().AsObject() );
            Assert.Equal( 1, plain![ "SchemaVersion" ]!.GetValue<int>() );
            Assert.DoesNotContain( plain[ "Items" ]![ 0 ]![ "Metadata" ]!.AsObject(), member => member.Key is "Publisher" or "Pages" or "Url" );

            session.ChangeCitations( project.Citations, older with
            {
                Items = older.Items.Add( new( new( "zotero", "user:1", "NEW" ), PublishedArticle ) )
            } );
            var reopened = await ReopenAtAsync( project, path );
            Assert.Equal( project.Citations, reopened.Citations );
            Assert.Equal( PublishedArticle, reopened.Citations.Items[ ^ 1 ].Metadata );

            JsonObject? stated = null;
            RewriteProjectManifest( path, manifest => stated = manifest[ "Citations" ]!.DeepClone().AsObject() );
            Assert.Equal( 2, stated![ "SchemaVersion" ]!.GetValue<int>() );
            RewriteProjectManifest( path, manifest => manifest[ "Citations" ]![ "SchemaVersion" ] = 3 );
            Assert.Equal( ErrorText.Format( ReferencesErrors.UnsupportedCitationLibraryVersion, 3, 2 ), ( await RefusedAsync( path ) ).Message );
            RewriteProjectManifest( path, manifest =>
            {
                manifest[ "Citations" ]![ "SchemaVersion" ] = 2;
                manifest[ "Citations" ]![ "Items" ]![ 0 ]![ "Reviewed" ] = true;
            } );
            Assert.Equal( ReferencesErrors.InvalidCitationLibrary, ( await RefusedAsync( path ) ).Message );
        } );
        return;

        static Task<InvalidDataException> RefusedAsync( string path ) =>
            Assert.ThrowsAsync<InvalidDataException>( () => ReferenceProject.LoadAsync( path, cancellationToken: TestContext.Current.CancellationToken ) );
    }

    // The forward rule that goes with version 2: a further detail of a record must not lock this build out as version 2 locks out older ones. It comes
    // back unchanged after saves, a style change and an update of the record from its provider, and it keeps the library at version 2.
    [ Fact( DisplayName = "Details of a newer BookProof in a citation record return unchanged after saves and an update of the record" ) ]
    public async Task UnknownRecordDetailsReturn()
    {
        var token = TestContext.Current.CancellationToken;
        var project = new ReviewProject
        {
            After = await CitationBook()
        };
        new EditingSession( project ).ChangeCitations( project.Citations, CitationRecords() );
        var genre = JsonNode.Parse( """{"Text":"Dissertation čćж","Pages":[1.50,null]}""" )!;
        await WithTemporaryProjectAsync( async path =>
        {
            await project.SaveAsync( path, token );
            RewriteProjectManifest( path,
                manifest =>
            {
                manifest[ "Citations" ]![ "SchemaVersion" ] = 2;
                manifest[ "Citations" ]![ "Items" ]![ 0 ]![ "Metadata" ]![ "Genre" ] = genre.DeepClone();
            } );
            var opened = await ReferenceProject.LoadAsync( path, cancellationToken: token );
            var saved = opened.Citations.Items[ 0 ];
            Assert.NotEqual( project.Citations.Items[ 0 ], saved );
            var read = saved with
            {
                Metadata = CitationRecords().Items[ 0 ].Metadata with
                {
                    Title = "Ново"
                }
            };
            PagedLibrary provider = new( new()
            {
                [ read.Key.Library ] = [ read ]
            }, [], 1 );
            var refresh = await ReferenceMetadataRefresh.ReadAsync( opened.Citations, [ read.Key ], provider, token );
            refresh.Commit( new( opened ) );
            var reopened = await ReopenAtAsync( opened, path );
            Assert.Equal( opened.Citations, reopened.Citations );
            RewriteProjectManifest( path,
                manifest =>
            {
                var citations = manifest[ "Citations" ]!;
                Assert.Equal( 2, citations[ "SchemaVersion" ]!.GetValue<int>() );
                Assert.Equal( "Ново", citations[ "Items" ]![ 0 ]![ "Metadata" ]![ "Title" ]!.GetValue<string>() );
                Assert.True( JsonNode.DeepEquals( genre, citations[ "Items" ]![ 0 ]![ "Metadata" ]![ "Genre" ] ) );
            } );
        } );
    }

    // A project from before this change holds the same record without the details. Importing its file again must complete it once; a record that
    // differs otherwise stays a conflict, and one that already states details is not replaced.
    [ Fact( DisplayName = "Importing a file again completes records without publication details and leaves other differences as conflicts" ) ]
    public void ImportCompletesOlderRecords()
    {
        var token = TestContext.Current.CancellationToken;
        BibliographicItem read = new( new( "bibtex", "fixture", "k" ), PublishedArticle );
        ReferenceImport import = new( [ read, read ], 0 );
        CitationLibrary older = new()
        {
            Items = [ .. CitationRecords().Items, read with
            {
                Metadata = PublishedArticle.WithoutPublication()
            } ]
        };
        var preview = import.Preview( older, true, token );
        Assert.True( preview is { CanImport: true, Written: 1, Duplicates: 1, Conflicts: 0, Added.IsEmpty: true } );
        Assert.Contains( ReferenceUiText.Format( ReferenceUiText.ReferenceImportCompletes, 1 ), preview.Summary, StringComparison.Ordinal );
        var completed = preview.Apply( older );
        Assert.Equal( [ .. older.Items.Take( 2 ), read ], completed.Items );
        Assert.False( import.Preview( completed, true, token ).CanImport );
        Assert.Equal( 2, import.Preview( older, token ).Conflicts );
        Assert.Equal( 2, import.Preview( Changed( older, item => item with
        {
            Title = "Anders"
        } ), true, token ).Conflicts );
        Assert.Equal( 2, import.Preview( Changed( completed, item => item with
        {
            Volume = "10"
        } ), true, token ).Conflicts );
        return;

        static CitationLibrary Changed( CitationLibrary library, Func<BibliographicMetadata, BibliographicMetadata> change ) => library with
        {
            Items = library.Items.SetItem( 2, library.Items[ 2 ] with
            {
                Metadata = change( library.Items[ 2 ].Metadata )
            } )
        };
    }
}
