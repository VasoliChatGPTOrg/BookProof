using System.Text.Json;
using System.Xml;
using AngleSharp.Css.Parser;
using Xunit;

namespace Vipl.BookProof.Tests;

public sealed partial class CoreSuite
{
    // #654. Both editors start with the supplied XHTML as the committed revision.
    private static async Task<( Book Book, EditingSession Session, SourceBuffer Buffer )> EditingSampleAsync( string path, string source )
    {
        var book = await LoadSourceSample( "revision.epub", TestContext.Current.CancellationToken );
        await book.ReplaceDocumentSourceAsync( path, source, ct: TestContext.Current.CancellationToken );
        var session = new EditingSession();
        session.SetBook( BookSide.Revision, book );
        var buffer = session.Open( BookSide.Revision, path );
        return ( book, session, buffer );
    }


    // Added with the tabbed EPUB source workspace (7f799be3), without an issue: source edits refresh projections, text
    // corrections go through the replacement DOM and the corrected source remains a well-formed document. Issue #500
    // (TD-53): the last step parsed the source and dropped the result; the parsed root is checked now, so the intent is stated.
    [ Fact( DisplayName = "HTML source edits refresh projections and preserve all other EPUB resources" ) ]
    public async Task HtmlEdits()
    {
        var book = await LoadSourceSample( "revision.epub", TestContext.Current.CancellationToken );
        var original = book.Resources.ToDictionary( x => x.Key, x => x.Value.ToArray() );
        var source = book.GetDocumentSource( "book.xhtml" ).Replace( "OCR error", "OCR correction" );
        await book.ReplaceDocumentSourceAsync( "book.xhtml", source, ct: TestContext.Current.CancellationToken );
        Assert.Contains( "OCR correction", DefaultProjection( book ).Text );
        var reload = await ReloadExportAsync( "edited.epub", book, TestContext.Current.CancellationToken );
        Assert.True( reload.GetDocumentSource( "book.xhtml" ) == source, "Applied source formatting was lost" );
        Assert.True( original.Where( x => x.Key != "book.xhtml" ).All( x => reload.Resources[ x.Key ].SequenceEqual( x.Value ) ), "Unrelated resources changed" );
        var projection = DefaultProjection( book );
        var token = projection.Tokens.First( x => x.Value == "correction" );
        TextEditor.Replace( projection, token.Start, token.Length, "fixed" );
        Assert.True( book.GetDocumentSource( "book.xhtml" ).Contains( "OCR fixed" ), "Text corrections did not use the replacement DOM" );
        CheckXhtmlDocument( book.GetDocumentSource( "book.xhtml" ) );
    }

    [ Fact( DisplayName = "Malformed XHTML and non-content source edits are rejected atomically" ) ]
    public async Task MalformedXhtml()
    {
        var book = await LoadSourceSample( "revision.epub", TestContext.Current.CancellationToken );
        var source = book.GetDocumentSource( "book.xhtml" );
        var dom = book.Documents[ 0 ].Dom;
        foreach ( var invalid in new[]
        {
            "<html xmlns='http://www.w3.org/1999/xhtml'><body><p>Unclosed</body></html>",
            "<html><body><p>Missing namespace</p></body></html>"
        }

        )
        {
            var rejected = false;
            try
            {
                await book.ReplaceDocumentSourceAsync( "book.xhtml", invalid, ct: TestContext.Current.CancellationToken );
            }
            catch ( Exception e ) when ( e is XmlException or InvalidDataException )
            {
                rejected = true;
            }

            Assert.True( rejected );
            Assert.True( ReferenceEquals( book.Documents[ 0 ].Dom, dom ) );
            Assert.True( book.GetDocumentSource( "book.xhtml" ) == source );
        }

        await Assert.ThrowsAnyAsync<InvalidOperationException>( () => book.ReplaceDocumentSourceAsync( "book.opf", source, ct: TestContext.Current.CancellationToken ) );
    }

    [ Fact( DisplayName = "Auxiliary XHTML source edits survive project save and export" ) ]
    public async Task AuxiliaryDocuments()
    {
        var book = await LoadSourceSample( "revision.epub", TestContext.Current.CancellationToken );
        var source = book.GetDocumentSource( "nav.xhtml" ).Replace( "A small editorial test", "Navigation title" );
        await book.ReplaceDocumentSourceAsync( "nav.xhtml", source, ct: TestContext.Current.CancellationToken );
        var project = new ReviewProject
        {
            After = book
        };
        await WithReopenedProjectAsync( project, loaded =>
        {
            var revision = loaded.After!;
            Assert.Equal( source, revision.GetDocumentSource( "nav.xhtml" ) );
            Assert.Single( revision.AuxiliaryDocuments );
        } );
    }

    [ Fact( DisplayName = "HTML source edits normalize legacy encoding declarations for UTF-8 export" ) ]
    public async Task SourceEditHistory()
    {
        var book = await Html( "<p>Old</p>" );
        await book.ReplaceDocumentSourceAsync( "test.html", "<html><head><meta charset='windows-1250'></head><body><p>č ć ш</p></body></html>", ct: TestContext.Current.CancellationToken );
        var reloaded = await ReloadExportAsync( "test.html", book, TestContext.Current.CancellationToken );
        Assert.Equal( "č ć ш", reloaded.Documents[ 0 ].Dom.Body!.TextContent );
    }

    [ Fact( DisplayName = "Design edits preserve inline tags, links and page marker identities" ) ]
    public void PreserveDesignMarkup()
    {
        using var design = new DesignDocument( "<html xmlns='http://www.w3.org/1999/xhtml'><body><p id='p1'>Ovo je <em>loš</em> tekst <a id='r1' href='#n1'>1</a><span id='pg7' role='doc-pagebreak'></span>.</p></body></html>" );
        design.ReplaceBlockText( design.Blocks[ 0 ], "Ovo je dobar tekst 1." );
        var xml = XDocument.Parse( design.Source );
        Assert.Contains( "<em>dobar</em>", design.Source );
        Assert.Contains( xml.Descendants(), e => ( string? ) e.Attribute( "id" ) == "pg7" );
        Assert.Contains( xml.Descendants(), e => ( string? ) e.Attribute( "href" ) == "#n1" );
        Assert.Equal( "Ovo je dobar tekst 1.", design.Blocks[ 0 ].TextContent );
    }

    [ Fact( DisplayName = "Design XHTML text edits survive draft application and export without rewriting surrounding XML" ) ]
    public async Task DesignText()
    {
        const string path = "book.xhtml";
        const string source = """
                                      <?xml version='1.0' encoding='utf-8'?>
                                      <?proof preserve='instruction'?>
                                      <!DOCTYPE html>
                                      <html xmlns='http://www.w3.org/1999/xhtml' xmlns:epub='http://www.idpf.org/2007/ops' xmlns:proof='urn:proof'>
                                        <head><title>Proof</title></head>
                                        <body>
                                          <p id='p1'>A <em id='word'>bad</em> reading&#46;<a id='ref1' epub:type='noteref' href='#note1'>1</a><span id='pg7' role='doc-pagebreak'/></p>
                                          <p id='blank'></p>
                                          <aside id='note1' epub:type='footnote'><p>Keep the note.</p></aside>
                                          <svg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 20 20'><proof:annotation><![CDATA[x < y]]></proof:annotation></svg>
                                          <p id='script'>Safe <script>value &lt; limit</script> text.</p>
                                        </body>
                                      </html>
                                      <!-- Keep everything outside the edited text. -->
                                      """;
        var ( book, session, buffer ) = await EditingSampleAsync( path, source );
        using var design = new DesignDocument( buffer.ValidPreview, book, path );
        var paragraph = design.Blocks.Single( block => block.Id == "p1" );
        var blank = design.Blocks.Single( block => block.Id == "blank" );
        var script = design.Blocks.Single( block => block.Id == "script" );
        Assert.True( design.CanEditBlock( paragraph ) && !design.CanEditBlock( script ), "Text must map to XHTML before it can be edited" );
        design.ReplaceBlockText( paragraph, "A better & <clear> reading.1" );
        design.ReplaceBlockText( blank, "New text" );
        design.ReplaceBlockText( blank, "More text" );
        var expected = source.Replace( ">bad</em>", ">better &amp; &lt;clear&gt;</em>" ).Replace( "id='blank'></p>", "id='blank'>More text</p>" );
        Assert.True( design.Source == expected, "Design rewrote XML outside the changed text" );
        session.UpdateDraft( buffer, design.Source );
        await session.ApplyDraftsAsync( ct: TestContext.Current.CancellationToken );
        var reopened = await ReloadExportAsync( "verified.epub", session.Project.After!, TestContext.Current.CancellationToken );
        Assert.True( reopened.GetDocumentSource( path ) == expected );
        Assert.True( book.Resources.Where( resource => resource.Key != path ).All( entry => reopened.Resources[ entry.Key ].SequenceEqual( entry.Value ) ) );
    }

    [ Fact( DisplayName = "Shared drafts are atomic, retain invalid source and support Undo/Redo" ) ]
    public async Task SharedDrafts()
    {
        var book = await LoadSourceSample( "revision.epub", TestContext.Current.CancellationToken );
        var session = RevisionSession( book );
        Assert.True( session.Workspace.Mode == WorkMode.Edit && session.Project.Before is null );
        var buffer = session.Open( BookSide.Revision, "book.xhtml" );
        var nav = session.Open( BookSide.Revision, "nav.xhtml" );
        var original = buffer.Baseline;
        session.UpdateDraft( buffer, original.Replace( "OCR error", "Edited text" ) );
        session.UpdateDraft( nav, "<html><broken>" );
        Assert.True( nav.Error is not null && nav.ValidPreview == nav.Baseline );
        await AssertApplyRefusedAsync( session, book );
        Assert.Contains( "Edited text", buffer.Draft );
        nav.Discard();
        await session.ApplyDraftsAsync( ct: TestContext.Current.CancellationToken );
        Assert.Contains( "Edited text", session.Project.After!.GetDocumentSource( "book.xhtml" ) );
        await session.UndoAsync( ct: TestContext.Current.CancellationToken );
        Assert.True( buffer.Draft == original );
        await session.RedoAsync( ct: TestContext.Current.CancellationToken );
        Assert.Contains( "Edited text", buffer.Draft );
        Assert.True( book.Resources.Where( x => x.Key != "book.xhtml" ).All( x => x.Value.SequenceEqual( session.Project.After!.Resources[ x.Key ] ) ) );
    }

    [ Fact( DisplayName = "Rejected correction leaves revision and Undo history unchanged" ) ]
    public async Task RejectedCorrections()
    {
        var before = await LoadSourceSample( "original.html", TestContext.Current.CancellationToken );
        var after = await LoadSourceSample( "revision.epub", TestContext.Current.CancellationToken );
        var session = new EditingSession( new ReviewProject
        {
            Before = before,
            After = after
        } );
        var comparison = ComparisonEngine.Compare( before, after, session.Project.Options, ct: TestContext.Current.CancellationToken );
        var rejected = false;
        try
        {
            await session.ReplaceChangeAsync( comparison, comparison.Changes[ 0 ], "\0", ct: TestContext.Current.CancellationToken );
        }
        catch ( Exception e ) when ( e is XmlException or ArgumentException or InvalidDataException )
        {
            rejected = true;
        }

        Assert.True( rejected && ReferenceEquals( after, session.Project.After ) && !session.CanUndo );
        Assert.DoesNotContain( after.AllDocuments, d => d.Dirty );
    }

    [ Fact( DisplayName = "PDF mapping never clamps invalid or overflowing indices into a plausible page" ) ]
    public void PdfMappingSafety()
    {
        var first = new PageMarker( "a#one", "1", "a", 0, 0 );
        var second = new PageMarker( "a#two", "2", "a", 10, 1 );
        var pages = new[] { first, second };
        var map = new PageMapping
        {
            Offset = - 4
        };
        Assert.True( map.Resolve( first, pages ) is null );
        map.Offset = int.MaxValue;
        Assert.True( map.Resolve( second, pages ) is null );
        map.Calibrate( first, int.MaxValue );
        Assert.True( map.Resolve( second, pages ) is null );
    }
}
