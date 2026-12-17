using System.Text.Json;
using System.Xml;
using AngleSharp.Css.Parser;
using Xunit;

namespace Vipl.BookProof.Tests;

public sealed partial class CoreSuite
{
    // Added with the tabbed EPUB source workspace (7f799be3), without an issue: source edits refresh projections, text
    // corrections go through the replacement DOM and the corrected source remains a well-formed document. Issue #500
    // (TD-53): the last step parsed the source and dropped the result; the parsed root is checked now, so the intent is stated.
    [ Fact( DisplayName = "HTML source edits refresh projections and preserve all other EPUB resources" ) ]
    public async Task HtmlEdits()
    {
        var book = await Sample( "revision.epub" );
        var original = book.Resources.ToDictionary( x => x.Key, x => x.Value.ToArray() );
        var source = book.GetDocumentSource( "book.xhtml" ).Replace( "OCR error", "OCR correction" );
        await book.ReplaceDocumentSourceAsync( "book.xhtml", source, ct: TestContext.Current.CancellationToken );
        Assert.Contains( "OCR correction", TextProjection.Build( book, new CompareOptions(), cancellationToken: TestContext.Current.CancellationToken ).Text );
        var reload = await Book.LoadBytesAsync( "edited.epub", await book.ExportBytesAsync( ct: TestContext.Current.CancellationToken ), ct: TestContext.Current.CancellationToken );
        Assert.True( reload.GetDocumentSource( "book.xhtml" ) == source, "Applied source formatting was lost" );
        Assert.True( original.Where( x => x.Key != "book.xhtml" ).All( x => reload.Resources[ x.Key ].SequenceEqual( x.Value ) ), "Unrelated resources changed" );
        var projection = TextProjection.Build( book, new CompareOptions(), cancellationToken: TestContext.Current.CancellationToken );
        var token = projection.Tokens.First( x => x.Value == "correction" );
        TextEditor.Replace( projection, token.Start, token.Length, "fixed" );
        Assert.True( book.GetDocumentSource( "book.xhtml" ).Contains( "OCR fixed" ), "Text corrections did not use the replacement DOM" );
        CheckXhtmlDocument( book.GetDocumentSource( "book.xhtml" ) );
    }

    [ Fact( DisplayName = "Malformed XHTML and non-content source edits are rejected atomically" ) ]
    public async Task MalformedXhtml()
    {
        var book = await Sample( "revision.epub" );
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

        var resourceRejected = false;
        try
        {
            await book.ReplaceDocumentSourceAsync( "book.opf", source, ct: TestContext.Current.CancellationToken );
        }
        catch ( InvalidOperationException )
        {
            resourceRejected = true;
        }

        Assert.True( resourceRejected );
    }

    [ Fact( DisplayName = "Auxiliary XHTML source edits survive project save and export" ) ]
    public async Task AuxiliaryDocuments()
    {
        var book = await Sample( "revision.epub" );
        var source = book.GetDocumentSource( "nav.xhtml" ).Replace( "A small editorial test", "Navigation title" );
        await book.ReplaceDocumentSourceAsync( "nav.xhtml", source, ct: TestContext.Current.CancellationToken );
        var project = new ReviewProject
        {
            After = book
        };
        var temp = Path.Combine( Path.GetTempPath(), Guid.NewGuid() + ".bookproof" );
        try
        {
            await project.SaveAsync( temp, cancellationToken: TestContext.Current.CancellationToken );
            var loaded = await ReviewProject.LoadAsync( temp, cancellationToken: TestContext.Current.CancellationToken );
            Assert.True( loaded.After!.GetDocumentSource( "nav.xhtml" ) == source );
            Assert.Single( loaded.After.AuxiliaryDocuments );
        }
        finally
        {
            File.Delete( temp );
        }
    }

    [ Fact( DisplayName = "HTML source edits normalize legacy encoding declarations for UTF-8 export" ) ]
    public async Task SourceEditHistory()
    {
        var book = await Html( "<p>Old</p>" );
        await book.ReplaceDocumentSourceAsync( "test.html", "<html><head><meta charset='windows-1250'></head><body><p>č ć ш</p></body></html>", ct: TestContext.Current.CancellationToken );
        var reloaded = await Book.LoadBytesAsync( "test.html", await book.ExportBytesAsync( ct: TestContext.Current.CancellationToken ), ct: TestContext.Current.CancellationToken );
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
        var book = await Sample( "revision.epub" );
        await book.ReplaceDocumentSourceAsync( path, source, ct: TestContext.Current.CancellationToken );
        var session = new EditingSession();
        session.SetBook( BookSide.Revision, book );
        var buffer = session.Open( BookSide.Revision, path );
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
        var reopened = await Book.LoadBytesAsync( "verified.epub", await session.Project.After!.ExportBytesAsync( ct: TestContext.Current.CancellationToken ), ct: TestContext.Current.CancellationToken );
        Assert.True( reopened.GetDocumentSource( path ) == expected );
        Assert.True( book.Resources.Where( resource => resource.Key != path ).All( entry => reopened.Resources[ entry.Key ].SequenceEqual( entry.Value ) ) );
    }

    [ Fact( DisplayName = "Shared drafts are atomic, retain invalid source and support Undo/Redo" ) ]
    public async Task SharedDrafts()
    {
        var book = await Sample( "revision.epub" );
        var session = RevisionSession( book );
        Assert.True( session.Workspace.Mode == WorkMode.Edit && session.Project.Before is null );
        var buffer = session.Open( BookSide.Revision, "book.xhtml" );
        var nav = session.Open( BookSide.Revision, "nav.xhtml" );
        var original = buffer.Baseline;
        session.UpdateDraft( buffer, original.Replace( "OCR error", "Edited text" ) );
        session.UpdateDraft( nav, "<html><broken>" );
        Assert.True( nav.Error is not null && nav.ValidPreview == nav.Baseline );
        var rejected = false;
        try
        {
            await session.ApplyDraftsAsync( ct: TestContext.Current.CancellationToken );
        }
        catch ( InvalidDataException )
        {
            rejected = true;
        }

        Assert.True( rejected && ReferenceEquals( session.Project.After, book ) );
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
        var before = await Sample( "original.html" );
        var after = await Sample( "revision.epub" );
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

    // Issue #89 (EDIT-03): a named style generates one reusable CSS rule; exporting it writes one clean rule and
    // preserves imported resources. Issue #512 (TD-65): the EPUB is built through the asynchronous EpubBook fixture.
    [ Fact( DisplayName = "Named styles export one clean reusable CSS rule and preserve imported resources" ) ]
    public async Task NamedStyles()
    {
        var book = await EpubBook( "styles.epub", "OPS/package.opf", new Dictionary<string, string>
        {
            [ "OPS/package.opf" ] = "<package xmlns='http://www.idpf.org/2007/opf'><metadata/><manifest><item id='main' href='Text/main.xhtml' media-type='application/xhtml+xml'/><item id='css' href='Styles/bookproof.css' media-type='text/css'/></manifest><spine><itemref idref='main'/></spine></package>",
            [ "OPS/Text/main.xhtml" ] = "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Book</title><link rel='stylesheet' href='../Styles/bookproof.css'/></head><body><p id='p1' class='prose'>Sample <em>text</em>.</p></body></html>",
            [ "OPS/Styles/bookproof.css" ] = ".prose { color: #223344; } /* imported */"
        } );
        var imported = book.Resources[ "OPS/Styles/bookproof.css" ].ToArray();
        var session = new EditingSession( new ReviewProject
        {
            After = book
        } );
        var style = BookStyles.Copy( BookStyles.Defaults[ 0 ] );
        style.Properties[ "color" ] = "#334455";
        style.Properties[ "background-color" ] = "#fff3cc";
        await session.ModifyStyleAsync( style, ct: TestContext.Current.CancellationToken );
        var cssBuffer = session.Open( BookSide.Revision, "OPS/Styles/bookproof-1.css" );
        style.Properties[ "font-size" ] = "1.1em";
        await session.ModifyStyleAsync( style, ct: TestContext.Current.CancellationToken );
        Assert.True( cssBuffer.Draft.Contains( "font-size: 1.1em;" ), "Open stylesheet source stayed stale after Modify style" );
        var reloaded = await Book.LoadBytesAsync( "export.epub", await session.Project.After!.ExportBytesAsync( ct: TestContext.Current.CancellationToken ), ct: TestContext.Current.CancellationToken );
        Assert.True( imported.SequenceEqual( reloaded.Resources[ "OPS/Styles/bookproof.css" ] ) );
        const string path = "OPS/Styles/bookproof-1.css";
        Assert.True( reloaded.Resources.ContainsKey( path ) );
        var css = Encoding.UTF8.GetString( reloaded.Resources[ path ].AsSpan() );
        var parsed = new CssParser().ParseStyleSheet( css );
        Assert.True( parsed.Rules.Count() == 1 && css.Contains( "font-size: 1.1em;" ) && css.Contains( "background-color: #fff3cc;" ) );
        Assert.Equal( "#334455", BookStyles.Catalog( reloaded ).Single( s => s.Id == "body" ).Properties[ "color" ] );
        var xml = XDocument.Parse( reloaded.GetDocumentSource( "OPS/Text/main.xhtml" ) );
        Assert.Equal( 1, xml.Descendants().Count( e => e.Name.LocalName == "link" && ( string? ) e.Attribute( "href" ) == "../Styles/bookproof-1.css" ) );
        Assert.DoesNotContain( xml.Descendants(), e => e.Attribute( "style" ) is not null );
        var manifest = Book.ReadXml( reloaded.Resources[ reloaded.PackagePath! ] );
        Assert.Equal( 1, manifest.Descendants().Count( e => ( string? ) e.Attribute( "href" ) == "Styles/bookproof-1.css" ) );
        Assert.Contains( BookStyles.Catalog( reloaded ), s => s.Id == "class:prose" );
        await session.UndoAsync( ct: TestContext.Current.CancellationToken );
        Assert.Equal( "1em", BookStyles.Catalog( session.Project.After! ).Single( s => s.Id == "body" ).Properties[ "font-size" ] );
        Assert.Contains( "font-size: 1em;", cssBuffer.Draft );
        await session.RedoAsync( ct: TestContext.Current.CancellationToken );
        Assert.Equal( "1.1em", BookStyles.Catalog( session.Project.After! ).Single( s => s.Id == "body" ).Properties[ "font-size" ] );
    }

    [ Fact( DisplayName = "Style transactions preserve drafts, reject invalid values atomically and retain text on Undo" ) ]
    public async Task StyleTransactions()
    {
        var session = new EditingSession( new ReviewProject
        {
            After = await Sample( "revision.epub" )
        } );
        var buffer = session.Open( BookSide.Revision, "book.xhtml" );
        session.UpdateDraft( buffer, buffer.Draft.Replace( "OCR error", "Edited before styling" ) );
        var style = BookStyles.Copy( BookStyles.Defaults[ 0 ] );
        var invalid = style with
        {
            Properties = new()
            {
                [ "font-family" ] = "Georgia; color:red"
            }
        };
        var rejected = false;
        try
        {
            await session.ModifyStyleAsync( invalid, ct: TestContext.Current.CancellationToken );
        }
        catch ( InvalidDataException )
        {
            rejected = true;
        }

        Assert.True( rejected && buffer.Modified && !session.CanUndo && !session.Project.After!.Resources.Keys.Any( k => k.Contains( "bookproof" ) ) );
        await session.ModifyStyleAsync( style, ct: TestContext.Current.CancellationToken );
        Assert.True( !buffer.Modified && buffer.Draft.Contains( "Edited before styling" ) );
        await session.UndoAsync( ct: TestContext.Current.CancellationToken );
        Assert.Contains( "Edited before styling", buffer.Draft );
        Assert.DoesNotContain( session.Project.After!.Resources.Keys, k => k.Contains( "bookproof" ) );
        await session.UndoAsync( ct: TestContext.Current.CancellationToken );
        Assert.Contains( "OCR error", buffer.Draft );
        var nav = session.Open( BookSide.Revision, "nav.xhtml" );
        session.UpdateDraft( nav, "<html><broken>" );
        var previous = session.Project.After;
        rejected = false;
        try
        {
            await session.ModifyStyleAsync( style, ct: TestContext.Current.CancellationToken );
        }
        catch ( BookOperationRefusedException )
        {
            rejected = true;
        }

        Assert.True( rejected && ReferenceEquals( previous, session.Project.After ) && nav.Draft == "<html><broken>" );
    }

    [ Fact( DisplayName = "Externally modified named stylesheets are preserved instead of regenerated" ) ]
    public async Task ExternalModification()
    {
        var session = new EditingSession( new ReviewProject
        {
            After = await Sample( "revision.epub" )
        } );
        var style = BookStyles.Copy( BookStyles.Defaults[ 0 ] ) with
        {
            Name = "Body */ alternate"
        };
        await session.ModifyStyleAsync( style, ct: TestContext.Current.CancellationToken );
        Assert.True( BookStyles.Catalog( session.Project.After! ).Single( s => s.Id == "body" ).Name == style.Name );
        var book = session.Project.After!;
        var path = book.Resources.Keys.Single( k => k.Contains( "bookproof" ) );
        var modified = Encoding.UTF8.GetBytes( Encoding.UTF8.GetString( book.Resources[ path ].AsSpan() ) + ".external { color: black; }" );
        book.Resources[ path ] = [ .. modified ];
        Assert.True( BookStyles.Catalog( book ).Single( item => item.Id == "body" ).Name == style.Name );
        var rejected = false;
        try
        {
            await session.ModifyStyleAsync( style, ct: TestContext.Current.CancellationToken );
        }
        catch ( InvalidDataException )
        {
            rejected = true;
        }

        Assert.True( rejected && ReferenceEquals( book, session.Project.After ) && book.Resources[ path ].SequenceEqual( modified ) );
        var css = Book.Decode( book.Resources[ path ] );
        var damaged = Encoding.UTF8.GetBytes( css.Insert( css.IndexOf( '[', StringComparison.Ordinal ), "invalid metadata " ) );
        book.Resources[ path ] = [ .. damaged ];
        Assert.True( BookStyles.Catalog( book ).Any( item => item.Id == BookStyles.BodyId ) && book.Resources[ path ].SequenceEqual( damaged ) );
    }

    // Issue #90 (EDIT-01): paragraph styles apply semantically; this protects the inline semantics inside a
    // restyled paragraph and a single generated rule per named style.
    [ Fact( DisplayName = "Paragraph styles preserve inline semantics and generate each named rule once" ) ]
    public async Task ParagraphStyles()
    {
        var book = await Sample( "revision.epub" );
        await book.ReplaceDocumentSourceAsync( "book.xhtml", "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Styles</title><style>.prose { color:#234567; }</style></head><body><p id='target' class='prose keep' xml:lang='en'>Lead <em>text</em> <a href='#target'>reference</a><span role='doc-pagebreak' id='page7' aria-label='7'></span>.</p><ul><li id='item'>List content</li></ul><table><tbody><tr><td id='cell'>Cell content</td></tr></tbody></table></body></html>", ct: TestContext.Current.CancellationToken );
        var session = new EditingSession( new ReviewProject
        {
            After = book
        } );
        var buffer = session.Open( BookSide.Revision, "book.xhtml" );
        var text = TextProjection.Build( book, new CompareOptions(), cancellationToken: TestContext.Current.CancellationToken ).Text;
        foreach ( var style in BookStyles.Defaults )
        {
            await session.ApplyStyleAsync( new( BookSide.Revision, buffer.Path, 0, buffer.Revision ), style.Id, ct: TestContext.Current.CancellationToken );
            var xml = XDocument.Parse( buffer.Draft );
            var target = xml.Descendants().Single( e => ( string? ) e.Attribute( "id" ) == "target" );
            Assert.True( target.Name.LocalName == style.Tag && target.Descendants().Any( e => e.Name.LocalName == "em" ) );
            Assert.True( target.Descendants().Any( e => ( string? ) e.Attribute( "href" ) == "#target" )
                && target.Descendants().Any( e => ( string? ) e.Attribute( "id" ) == "page7" ) );
            var classes = ( ( string? ) target.Attribute( "class" ) )!.Split( ' ' );
            Assert.True( classes.Contains( "prose" ) && classes.Contains( "keep" ) && classes.Count( c => c.StartsWith( "bp-", StringComparison.Ordinal ) ) == 1 );
            Assert.DoesNotContain( xml.Descendants(), e => e.Attribute( "style" ) is not null );
            Assert.True( TextProjection.Build( session.Project.After!, new CompareOptions(), cancellationToken: TestContext.Current.CancellationToken ).Text == text,
                style.Id + " changed projection: " + JsonSerializer.Serialize( TextProjection.Build( session.Project.After!, new CompareOptions(), cancellationToken: TestContext.Current.CancellationToken ).Text, FixtureJson.Default.String ) + " vs " + JsonSerializer.Serialize( text, FixtureJson.Default.String ) );
        }

        var cssPath = session.Project.After!.Resources.Keys.Single( k => k.Contains( "bookproof" ) );
        var sheet = new CssParser().ParseStyleSheet( Encoding.UTF8.GetString( session.Project.After.Resources[ cssPath ].AsSpan() ) );
        Assert.Equal( 9, sheet.Rules.Count() );
        await session.ApplyStyleAsync( new( BookSide.Revision, buffer.Path, 0, buffer.Revision ), "class:keep", ct: TestContext.Current.CancellationToken );
        Assert.Equal( "p", XDocument.Parse( buffer.Draft ).Descendants().Single( e => ( string? ) e.Attribute( "id" ) == "target" ).Name.LocalName );
        await session.ApplyStyleAsync( new( BookSide.Revision, buffer.Path, 1, buffer.Revision ), "heading-2", ct: TestContext.Current.CancellationToken );
        await session.ApplyStyleAsync( new( BookSide.Revision, buffer.Path, 2, buffer.Revision ), "quote", ct: TestContext.Current.CancellationToken );
        var result = XDocument.Parse( buffer.Draft );
        Assert.Equal( "h2", result.Descendants().Single( e => ( string? ) e.Attribute( "id" ) == "item" ).Elements().Single().Name.LocalName );
        Assert.Equal( "blockquote", result.Descendants().Single( e => ( string? ) e.Attribute( "id" ) == "cell" ).Elements().Single().Name.LocalName );
        using var design = new DesignDocument( buffer.Draft, session.Project.After, buffer.Path );
        Assert.True( design.Blocks.Count == 3, "List/table containers were rendered twice" );
        Assert.True( DesignDocument.Formatting( design.Blocks[ 1 ] ).GetValueOrDefault( "font-weight" ) is "bold" or "700" );
        Assert.DoesNotContain( "data-bookproof-injected", design.Source );
    }

    // Issue #90 (EDIT-01): paragraph styles apply only to editable revision content; this protects the refusal of
    // originals and stale drafts and the exact source ranges a selection maps to.
    [ Fact( DisplayName = "Paragraph style selection rejects originals and stale drafts and maps exact source ranges" ) ]
    public async Task ParagraphStyleHistory()
    {
        const string source = "<html xmlns='http://www.w3.org/1999/xhtml'>\r\n<head><title>Title</title></head><body>\r\n<p>First <em>sample</em></p>\r\n<p>Second</p></body></html>";
        using ( var design = new DesignDocument( source ) )
        {
            Assert.Equal( 0, design.BlockAtSourceOffset( source.IndexOf( "sample", StringComparison.Ordinal ) ) );
            Assert.Equal( 1, design.BlockAtSourceOffset( source.IndexOf( "Second", StringComparison.Ordinal ) ) );
            Assert.True( design.BlockAtSourceOffset( source.IndexOf( "Title", StringComparison.Ordinal ) ) is null );
            Assert.True( design.BlockAtSourceOffset( source.Length - 1 ) is null );
        }

        var session = new EditingSession( new ReviewProject
        {
            Before = await Sample( "original.html" ),
            After = await Sample( "revision.epub" )
        } );
        var previous = session.Project.After;
        var rejected = false;
        try
        {
            await session.ApplyStyleAsync( new( BookSide.Original, "original.html", 0, 0 ), "heading-1", ct: TestContext.Current.CancellationToken );
        }
        catch ( InvalidOperationException )
        {
            rejected = true;
        }

        Assert.True( rejected && ReferenceEquals( previous, session.Project.After ) && !session.CanUndo );
        var buffer = session.Open( BookSide.Revision, "book.xhtml" );
        var selection = new ParagraphSelection( BookSide.Revision, buffer.Path, 0, buffer.Revision );
        session.UpdateDraft( buffer, buffer.Draft.Replace( "OCR error", "Pending text" ) );
        rejected = false;
        try
        {
            await session.ApplyStyleAsync( selection, "heading-1", ct: TestContext.Current.CancellationToken );
        }
        catch ( InvalidOperationException )
        {
            rejected = true;
        }

        Assert.True( rejected && buffer.Draft.Contains( "Pending text" ) && !session.CanUndo );
    }

    [ Fact( DisplayName = "Default style identity follows catalog tags and created styles stay managed and replaceable" ) ]
    public async Task DefaultStyleIdentity()
    {
        foreach ( var style in BookStyles.Defaults.Where( style => style.Id != "subtitle" ) )
        {
            Assert.True( BookStyles.DefaultIdFor( style.Tag! ) == style.Id, style.Id + " was not the default for " + style.Tag );
        }

        Assert.True( BookStyles.DefaultIdFor( HtmlTags.Paragraph ) == "body"
            && BookStyles.DefaultIdFor( HtmlTags.Heading3 ) == "heading-3"
            && BookStyles.DefaultIdFor( HtmlTags.Blockquote ) == "quote", "Persisted default style identifiers changed" );
        Assert.True( BookStyles.DefaultIdFor( HtmlTags.ListItem ) == BookStyles.BodyId && BookStyles.DefaultIdFor( HtmlTags.TableCell ) == BookStyles.BodyId );
        var quote = BookStyles.Defaults.Single( style => style.Id == BookStyles.QuoteId );
        var created = BookStyles.CreateUserStyle( quote, "Izdvojeni citat" );
        var sibling = BookStyles.CreateUserStyle( quote, "Izdvojeni citat" );
        Assert.True( created.Id != sibling.Id
            && created.ClassName != sibling.ClassName
            && created is { Tag: HtmlTags.Blockquote, Name: "Izdvojeni citat" } );
        Assert.True( BookStyles.Defaults.All( style => style.Id != created.Id && style.ClassName != created.ClassName ) );
        created.Properties[ CssProperties.Color ] = "#334455";
        Assert.False( quote.Properties.ContainsKey( CssProperties.Color ), "Created style shared the template declarations" );
        Assert.True( BookStyles.CreateUserStyle( quote with
        {
            Tag = null
        }, "Bez oznake" ).Tag == HtmlTags.Paragraph );
        BookStyles.Validate( created );
        var session = new EditingSession( new ReviewProject
        {
            After = await Sample( "revision.epub" )
        } );
        await session.ModifyStyleAsync( created, ct: TestContext.Current.CancellationToken );
        Assert.Equal( "#334455", BookStyles.Catalog( session.Project.After! ).Single( style => style.Id == created.Id ).Properties[ CssProperties.Color ] );
        var buffer = session.Open( BookSide.Revision, "book.xhtml" );
        await session.ApplyStyleAsync( new( BookSide.Revision, buffer.Path, 1, buffer.Revision ), created.Id, ct: TestContext.Current.CancellationToken );
        Assert.True( buffer.Draft.Contains( created.ClassName, StringComparison.Ordinal ) && buffer.Draft.Contains( "<blockquote", StringComparison.Ordinal ) );
        await session.ApplyStyleAsync( new( BookSide.Revision, buffer.Path, 1, buffer.Revision ), BookStyles.BodyId, ct: TestContext.Current.CancellationToken );
        Assert.True( !buffer.Draft.Contains( created.ClassName, StringComparison.Ordinal )
            && buffer.Draft.Contains( "bp-body", StringComparison.Ordinal ), "Replacing a created style left its managed class behind" );
    }

    // Introduced by commit 0bd75a6d ("Preserve imported style specificity and migrate named CSS catalogs safely");
    // no issue is recorded for it. It protects the specificity of imported styles and the migration of legacy
    // catalogs.
    [ Fact( DisplayName = "Imported paragraph styles keep common CSS specificity and legacy catalogs migrate safely" ) ]
    public async Task ImportedStyles()
    {
        var book = await Sample( "revision.epub" );
        await book.ReplaceDocumentSourceAsync( "book.xhtml", "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Style specificity</title><style>p.prose { font-size: 12px; color: #123456; }</style></head><body><p class='prose'>Imported paragraph</p></body></html>", ct: TestContext.Current.CancellationToken );
        var session = new EditingSession( new ReviewProject
        {
            After = book
        } );
        var imported = BookStyles.Catalog( book ).Single( s => s.Id == "class:prose" );
        Assert.True( imported.Tag == "p" && imported.Properties[ "font-size" ] == "12px" );
        imported.Properties[ "font-size" ] = "18pt";
        await session.ModifyStyleAsync( imported, ct: TestContext.Current.CancellationToken );
        using ( var design = new DesignDocument( session.Project.After!.GetDocumentSource( "book.xhtml" ), session.Project.After, "book.xhtml" ) )
        {
            Assert.True( DesignDocument.Formatting( design.Blocks[ 0 ] )[ "font-size" ] == "24px", "The original p.class rule overrode the edited style" );
        }

        Assert.True( session.Project.After!.GetDocumentSource( "book.xhtml" ).Contains( "font-size: 12px" ), "Imported CSS was rewritten" );
        await session.ModifyStyleAsync( BookStyles.Copy( BookStyles.Defaults[ 0 ] ), ct: TestContext.Current.CancellationToken );
        book = session.Project.After!;
        var path = book.Resources.Keys.Single( k => k.Contains( "bookproof" ) );
        var legacy = Encoding.UTF8.GetString( book.Resources[ path ].AsSpan() ).Replace( "named styles v2", "named styles v1" ).Replace( "p.bp-body {", ".bp-body {" ).Replace( "p.prose {", ".prose {" );
        book.Resources[ path ] = [ .. Encoding.UTF8.GetBytes( legacy ) ];
        Assert.Equal( "18pt", BookStyles.Catalog( book ).Single( s => s.Id == "class:prose" ).Properties[ "font-size" ] );
        await session.ModifyStyleAsync( BookStyles.Copy( BookStyles.Defaults[ 0 ] ), ct: TestContext.Current.CancellationToken );
        var updated = Encoding.UTF8.GetString( session.Project.After!.Resources[ path ].AsSpan() );
        Assert.True( updated.StartsWith( "/* BookProof named styles v2", StringComparison.Ordinal )
            && updated.Contains( "p.prose {" )
            && updated.Contains( "p.bp-body {" ) );
    }
}
