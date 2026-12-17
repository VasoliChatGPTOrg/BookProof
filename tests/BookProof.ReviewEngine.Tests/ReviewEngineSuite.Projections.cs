using Xunit;

namespace Vipl.BookProof.ReviewEngine.Tests;

public sealed partial class ReviewEngineSuite
{
    // #667. Both projection regressions compare the main text and footnote scopes independently.
    private static async Task CheckFootnoteChangesAsync( string source, string revised, int expected, bool checkAll = false )
    {
        var original = await Html( source );
        var revision = await Html( revised );
        Assert.Empty( Compare( original, revision ).Changes );
        Assert.True( Compare( original, revision, TextScope.Footnotes ).Changes.Count == expected );
        if ( checkAll )
        {
            Assert.Empty( Compare( original, revision, TextScope.All ).Changes );
        }
    }

    // #667. Each significant change is discoverable and reports the actual text pair.
    [ Theory( DisplayName = "Negation, punctuation, case and numbers remain significant" ) ]
    [ InlineData( "nije tačno", "jeste tačno" ) ]
    [ InlineData( "A, B", "A B" ) ]
    [ InlineData( "Kant", "kant" ) ]
    [ InlineData( "1790", "1791" ) ]
    [ InlineData( "č", "ć" ) ]
    public async Task NegationAndPunctuation( string original, string revision )
    {
        Assert.NotEmpty( Compare( await Html( $"<p>{original}</p>" ), await Html( $"<p>{revision}</p>" ) ).Changes );
    }

    [ Fact( DisplayName = "Soft hyphens are configurable" ) ]
    public async Task SoftHyphens()
    {
        var a = await Html( "<p>filo\u00adzofija</p>" );
        var b = await Html( "<p>filozofija</p>" );
        Assert.Empty( Compare( a, b ).Changes );
        Assert.True( ComparisonEngine.Compare( a, b, new CompareOptions( IgnoreSoftHyphens: false ), ct: TestContext.Current.CancellationToken ).Changes.Count > 0 );
    }

    // Imported with the original source (f19c93bd), without an issue: replacing a change keeps the inline element around it
    // and leaves a well-formed document. Issue #500 (TD-53): the serialized document was parsed and the result dropped; the
    // parsed root is checked now.
    // #656. Restore the same single difference operation for inline markup and whitespace regressions.
    private static async Task<( Book Original, Book Revision )> RestoreSingleChangeAsync( string original, string revision )
    {
        var a = await Html( original );
        var b = await Html( revision );
        var comparison = Compare( a, b );
        var change = comparison.Changes.Single();
        TextEditor.Replace( comparison.After, change.AfterStart, change.AfterLength, change.BeforeText );
        return ( a, b );
    }

    [ Fact( DisplayName = "Replacing a diff preserves inline elements" ) ]
    public async Task ReplaceDifference()
    {
        var ( a, b ) = await RestoreSingleChangeAsync( "<p>Ovo je <i>dobar</i> tekst.</p>", "<p>Ovo je <i>loš</i> tekst.</p>" );
        Assert.Empty( Compare( a, b ).Changes );
        Assert.Equal( "dobar", b.Documents[ 0 ].Dom.QuerySelector( "i" )?.TextContent );
        CheckXhtmlDocument( b.Documents[ 0 ].Serialize() );
    }

    [ Fact( DisplayName = "Restoring deleted words retains spaces" ) ]
    public async Task RestoreDeletion()
    {
        var ( a, b ) = await RestoreSingleChangeAsync( "<p>We have two books.</p>", "<p>We have books.</p>" );
        Assert.True( Compare( a, b ).Changes.Count == 0, b.Documents[ 0 ].Dom.Body!.TextContent );
    }

    [ Fact( DisplayName = "Review project round-trip keeps books, review state and mapping" ) ]
    public async Task ReviewProjectRoundTrip()
    {
        var a = await Html( "<p>Before</p>" );
        var b = await Html( "<p>After</p>" );
        var p = new ReviewProject
        {
            Before = a,
            After = b,
            Reviewed = [ "test" ],
            PageMapping = new PageMapping
            {
                Offset = 4
            }
        };
        await WithReopenedProjectAsync( p,
            loaded =>
        {
            Assert.Contains( "test", loaded.Reviewed );
            Assert.Equal( 4, loaded.PageMapping.Offset );
            Assert.Single( Compare( loaded.Before!, loaded.After! ).Changes );
        },
            TestContext.Current.CancellationToken );
    }

    [ Fact( DisplayName = "Randomized word edits preserve the unchanged-book invariant" ) ]
    public async Task RandomizedDiff()
    {
        var random = new Random( 42 );
        for ( var n = 0; n < 80; n ++ )
        {
            var words = Enumerable.Range( 0, random.Next( 1, 90 ) ).Select( _ => "w" + random.Next( 15 ) ).ToList();
            var edited = words.ToList();
            edited.Insert( random.Next( edited.Count + 1 ), "newword" );
            var a = await Html( "<p>" + string.Join( ' ', words ) + "</p>" );
            var b = await Html( "<p>" + string.Join( ' ', edited ) + "</p>" );
            var c = Compare( a, b );
            Assert.True( c.Changes.Count > 0 );
            foreach ( var h in c.Changes.OrderByDescending( x => x.AfterStart ) )
            {
                TextEditor.Replace( c.After, h.AfterStart, h.AfterLength, h.BeforeText );
            }

            Assert.Empty( Compare( a, b ).Changes );
        }
    }

    // Imported with the original source (f19c93bd), without an issue: an edited EPUB exports XML and keeps unedited resources.
    // Issue #500 (TD-53): the exported document was parsed and the result dropped; the parsed root is checked now.
    [ Fact( DisplayName = "Edited EPUB remains XML and preserves unedited resources" ) ]
    public async Task EditedEpub()
    {
        var b = await LoadSourceSample( "revision.epub", TestContext.Current.CancellationToken );
        var before = b.Resources.ToDictionary( x => x.Key, x => x.Value );
        var p = DefaultProjection( b );
        var token = p.Tokens.First( x => x.Value == "error" );
        TextEditor.Replace( p, token.Start, token.Length, "correction" );
        var bytes = await b.ExportBytesAsync( ct: TestContext.Current.CancellationToken );
        var loaded = await Book.LoadBytesAsync( "edited.epub", bytes, ct: TestContext.Current.CancellationToken );
        CheckXhtmlDocument( Book.Decode( loaded.Resources[ "book.xhtml" ] ) );
        Assert.Contains( "correction", Book.Decode( loaded.Resources[ "book.xhtml" ] ) );
        Assert.True( before.Where( x => x.Key != "book.xhtml" ).All( x => loaded.Resources[ x.Key ].SequenceEqual( x.Value ) ) );
        Assert.DoesNotContain( "data-bookproof-injected", Book.Decode( loaded.Resources[ "book.xhtml" ] ) );
    }

    // Part of the imported source f19c93bd "Import BookProof source from supplied archive" (no issue cited): footnotes
    // in a document outside the spine are inspected, compared and exported. Issue #512 (TD-65): the EPUB is built
    // through the asynchronous EpubBook fixture.
    [ Fact( DisplayName = "Footnotes outside the spine are inspected, compared and exportable" ) ]
    public async Task ExternalFootnotes()
    {
        var b = await EpubBook( "notes.epub", "book.opf", new Dictionary<string, string>
        {
            [ "book.opf" ] = "<package><metadata/><manifest><item id='main' href='main.xhtml' media-type='application/xhtml+xml'/><item id='notes' href='notes.xhtml' media-type='application/xhtml+xml'/></manifest><spine><itemref idref='main'/></spine></package>",
            [ "main.xhtml" ] = "<html xmlns:epub='http://www.idpf.org/2007/ops'><body><p>Main<a id='r' href='notes.xhtml#n' epub:type='noteref'>1</a></p></body></html>",
            [ "notes.xhtml" ] = "<html xmlns:epub='http://www.idpf.org/2007/ops'><body><aside id='n' epub:type='footnote'><a href='main.xhtml#r'>1</a><p>Note text</p></aside></body></html>"
        } );
        Assert.True( b.Documents.Count == 1 && b.AuxiliaryDocuments.Count == 1 );
        Assert.True( Inspector.Inspect( b, new ValidationProfile(), cancellationToken: TestContext.Current.CancellationToken ).All( x => x.Name != "Broken footnote reference" ) );
        var p = TextProjection.Build( b, new CompareOptions( Scope: TextScope.Footnotes ), cancellationToken: TestContext.Current.CancellationToken );
        Assert.Contains( "Note text", p.Text );
        var token = p.Tokens.First( x => x.Value == "Note" );
        TextEditor.Replace( p, token.Start, token.Length, "Edited" );
        var reloaded = await ReloadExportAsync( "notes.epub", b, TestContext.Current.CancellationToken );
        Assert.Contains( "Edited text", TextProjection.Build( reloaded, new CompareOptions( Scope: TextScope.Footnotes ), cancellationToken: TestContext.Current.CancellationToken ).Text );
    }

    [ Fact( DisplayName = "Moving footnote bodies leaves main and note text unchanged" ) ]
    public async Task MovingFootnote()
    {
        await CheckFootnoteChangesAsync( $"<p>Prvo{NoteReferenceMarkup}.</p>{FootnoteMarkup}<p>Drugo.</p>", $"<p>Prvo{NoteReferenceMarkup}.</p><p>Drugo.</p>{FootnoteMarkup}", 0, checkAll: true );
    }

    [ Fact( DisplayName = "Footnote body correction is isolated from main text" ) ]
    public async Task FootnoteBody()
    {
        await CheckFootnoteChangesAsync( $"<p>Prvo{NoteReferenceMarkup}.</p>{FootnoteMarkup}", $"<p>Prvo{NoteReferenceMarkup}.</p>{FootnoteMarkup.Replace( "Tekst", "Sadržaj" )}", 1 );
    }
}
