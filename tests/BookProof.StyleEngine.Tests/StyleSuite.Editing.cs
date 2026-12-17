using System.Text.Json;
using System.Xml;
using AngleSharp.Css.Parser;
using Xunit;

namespace Vipl.BookProof.StyleEngine.Tests;

public sealed partial class StyleSuite
{
    // #667 and #677. Load the same sample while keeping the stylesheet under test in each case.
    private static async Task<( Book Book, EditingSession Session )> StyleSampleAsync( string source )
    {
        var book = await LoadSourceSample( "revision.epub", TestContext.Current.CancellationToken );
        await book.ReplaceDocumentSourceAsync( "book.xhtml", source, ct: TestContext.Current.CancellationToken );
        var session = new EditingSession( new ReviewProject
        {
            After = book
        } );
        return ( book, session );
    }

    private static string BodyFontSize( EditingSession session ) =>
        BookStyles.Catalog( session.Project.After! ).Single( style => style.Id == "body" ).Properties[ "font-size" ];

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
        var reloaded = await ReloadExportAsync( "export.epub", session.Project.After!, TestContext.Current.CancellationToken );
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
        Assert.Equal( "1em", BodyFontSize( session ) );
        Assert.Contains( "font-size: 1em;", cssBuffer.Draft );
        await session.RedoAsync( ct: TestContext.Current.CancellationToken );
        Assert.Equal( "1.1em", BodyFontSize( session ) );
    }

    [ Fact( DisplayName = "Style transactions preserve drafts, reject invalid values atomically and retain text on Undo" ) ]
    public async Task StyleTransactions()
    {
        var session = new EditingSession( new ReviewProject
        {
            After = await LoadSourceSample( "revision.epub", TestContext.Current.CancellationToken )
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
            After = await LoadSourceSample( "revision.epub", TestContext.Current.CancellationToken )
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
        await Assert.ThrowsAnyAsync<InvalidDataException>( () => session.ModifyStyleAsync( style, ct: TestContext.Current.CancellationToken ) );
        Assert.Same( book, session.Project.After );
        Assert.Equal( modified, book.Resources[ path ] );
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
        var ( book, session ) = await StyleSampleAsync( "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Styles</title><style>.prose { color:#234567; }</style></head><body><p id='target' class='prose keep' xml:lang='en'>Lead <em>text</em> <a href='#target'>reference</a><span role='doc-pagebreak' id='page7' aria-label='7'></span>.</p><ul><li id='item'>List content</li></ul><table><tbody><tr><td id='cell'>Cell content</td></tr></tbody></table></body></html>" );
        var buffer = session.Open( BookSide.Revision, "book.xhtml" );
        var text = DefaultProjection( book ).Text;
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
            Assert.True( DefaultProjection( session.Project.After! ).Text == text,
                style.Id + " changed projection: " + JsonSerializer.Serialize( DefaultProjection( session.Project.After! ).Text, FixtureJson.Default.String ) + " vs " + JsonSerializer.Serialize( text, FixtureJson.Default.String ) );
        }

        var cssPath = session.Project.After!.Resources.Keys.Single( k => k.Contains( "bookproof" ) );
        var sheet = new CssParser().ParseStyleSheet( Encoding.UTF8.GetString( session.Project.After.Resources[ cssPath ].AsSpan() ) );
        Assert.Equal( 9, sheet.Rules.Count() );
        await session.ApplyStyleAsync( new( BookSide.Revision, buffer.Path, 0, buffer.Revision ), "class:keep", ct: TestContext.Current.CancellationToken );
        Assert.Equal( "p", XDocument.Parse( buffer.Draft ).Descendants().Single( e => ( string? ) e.Attribute( "id" ) == "target" ).Name.LocalName );
        await session.ApplyStyleAsync( new( BookSide.Revision, buffer.Path, 1, buffer.Revision ), "heading-2", ct: TestContext.Current.CancellationToken );
        await session.ApplyStyleAsync( new( BookSide.Revision, buffer.Path, 2, buffer.Revision ), "quote", ct: TestContext.Current.CancellationToken );
        var result = XDocument.Parse( buffer.Draft );
        Assert.Equal( "h2", ListElement( result, "item" ).Elements().Single().Name.LocalName );
        Assert.Equal( "blockquote", ListElement( result, "cell" ).Elements().Single().Name.LocalName );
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
            Before = await LoadSourceSample( "original.html", TestContext.Current.CancellationToken ),
            After = await LoadSourceSample( "revision.epub", TestContext.Current.CancellationToken )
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
            After = await LoadSourceSample( "revision.epub", TestContext.Current.CancellationToken )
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
        var ( book, session ) = await StyleSampleAsync( "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Style specificity</title><style>p.prose { font-size: 12px; color: #123456; }</style></head><body><p class='prose'>Imported paragraph</p></body></html>" );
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
