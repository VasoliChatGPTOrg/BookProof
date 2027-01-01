using System.Globalization;
using Xunit;

namespace Vipl.BookProof.SourceEditing.Tests;

public sealed partial class SourceEditingSuite
{
    // #704. Completion gathers the stored context from the other documents, in spine then auxiliary order.
    [ Fact( DisplayName = "Completion captures classes anchors and styles in order and leaves the active document to its draft" ) ]
    public async Task CapturesOtherDocumentsForCompletion()
    {
        const string active = "active.xhtml";
        const string chapter = "chapter.xhtml";
        const string notes = "notes.xhtml";
        const string declared = ".declared {}";
        const string file = ".file {}";
        const string embedded = ".embedded {}";
        const string appendix = ".appendix {}";
        const string package = """
            <package xmlns='http://www.idpf.org/2007/opf' version='3.0'>
              <metadata/>
              <manifest>
                <item id='active' href='active.xhtml' media-type='application/xhtml+xml'/>
                <item id='chapter' href='chapter.xhtml' media-type='application/xhtml+xml'/>
                <item id='notes' href='notes.xhtml' media-type='application/xhtml+xml'/>
                <item id='styles' href='declared.data' media-type='text/css'/>
              </manifest>
              <spine><itemref idref='active'/><itemref idref='chapter'/></spine>
            </package>
            """;
        var book = await EpubBook( "completion.epub",
            "package.opf",
            new Dictionary<string, string>
            {
                [ "package.opf" ] = package,
                [ active ] = XhtmlSource( "<style>.active {}</style><p id='active' class='active'>Active</p>" ),
                [ chapter ] = XhtmlSource( $"<style>{embedded}</style><p id='first' class='shared lead'>Chapter</p><p id='again' class='lead'/>" ),
                [ notes ] = XhtmlSource( $"<style>{appendix}</style><p id='last' class='shared Lead'>Notes</p>" ),
                [ "declared.data" ] = declared,
                [ "site.css" ] = file
            } );
        var profile = new ValidationProfile
        {
            AllowedClasses = ValidationProfile.Set( [ "profile", "shared" ] )
        };
        var catalog = SourceCompletionCatalog.Capture( book, profile, active );
        Assert.True( catalog.Classes.SequenceEqual( [ .. profile.AllowedClasses, "lead", "Lead" ] ) );
        Assert.True( catalog.Targets.SequenceEqual( [ new( chapter, "first" ), new( chapter, "again" ), new( notes, "last" ) ] ) );
        Assert.True( catalog.Styles.SequenceEqual( [ declared, file, embedded, appendix ] ) );
    }

    // The completion checks moved from the integrated Core suite (CoreSuite.SourceTransforms.cs and
    // CoreSuite.VocabularyCompletion.cs) together with the completion engine, which this package owns since the owner
    // direction of 2026-12-15 under #644 (a module owns its whole domain and its tests). The assertions are unchanged.
    // Issue #150 (CODE-03): completion offers valid elements, attributes, classes, IDs and resources from the
    // active EPUB; this protects the profile context, namespaces and exact replacement ranges. Issue #407 (37aae05d)
    // added the places where typing offers completion by itself.
    [ Fact( DisplayName = "XHTML completion uses local profile context classes IDs resources namespaces and exact ranges" ) ]
    public async Task SuggestsXhtml()
    {
        var profile = new ValidationProfile();
        var book = await Html( "<p class='book-class' id='other'>Book</p>" );
        book.Resources[ "styles/site.css" ] = [ .. ".style-only { color: red; background: url('image.svg'); } /* .ghost {} */ @media screen { [title='.fake'] .nested { color: blue; } }"u8 ];
        var catalog = SourceCompletionCatalog.Capture( book, profile, "Text/chapter.xhtml" ) with
        {
            Paths = [ "Text/chapter.xhtml", "Images/cover & page.png", "Text/notes.xhtml" ],
            Targets = [ new( "Text/notes.xhtml", "note-č" ) ]
        };
        const string header = "<html xmlns='http://www.w3.org/1999/xhtml' xmlns:epub='http://www.idpf.org/2007/ops'><head/><body>";
        Assert.True( At( "<ul><|>" )!.Entries.Select( e => e.Text ).SequenceEqual( new[] { "li" } ) );
        AssertOnlyCompletion( "<p><st|rong>", "strong" );
        var range = At( "<p><st|rong>" )!;
        Assert.Equal( 6, range.End - range.Start );
        AssertOnlyCompletion( "<p></|>", "p" );
        AssertOnlyCompletion( "<p id='p' cl|ass='x'>", "class" );
        Assert.DoesNotContain( At( "<p id='p' |>" )!.Entries, e => e.Text == "id" );
        Assert.Contains( At( "<p class='bo|'>" )!.Entries, e => e.Text == "book-class" );
        AssertOnlyCompletion( "<p class='body-text style-|'>", "style-only" );
        Assert.DoesNotContain( At( "<p class='|'>" )!.Entries, e => e.Text is "svg" or "ghost" or "fake" );
        AssertOnlyCompletion( "<p class='nested|'>", "nested" );
        AssertOnlyCompletion( "<p id='here'>Text</p><a href='#he|'>", "#here" );
        Assert.Contains( At( "<a href='notes|'>" )!.Entries, e => e.Text == "notes.xhtml#note-%C4%8D" );
        AssertOnlyCompletion( "<img src='../Images/co|'/>", "../Images/cover%20%26%20page.png" );
        Assert.True( At( "<p id='item'/><p id='item|'>" )!.Entries.All( e => e.Text != "item" ) );
        AssertOnlyCompletion( "<p id='label'/><p aria-labelledby='la|'>", "label" );
        Assert.True( At( "<!-- <p cl| -->" ) is null && At( "<![CDATA[<p cl|]]>" ) is null && At( "<p>Plain |text" ) is null && At( "<p onclick='|'>" ) is null );
        Assert.True( At( "<p xmlns:c='urn:custom'><c:box cl|>" ) is null );
        const string qualified = "<h:html xmlns:h='http://www.w3.org/1999/xhtml'><h:head/><h:body><h:st";
        Assert.Equal( "h:strong", SourceCompletion.Suggest( catalog, qualified, "Text/chapter.xhtml", qualified.Length, cancellationToken: TestContext.Current.CancellationToken )!.Entries.Single().Text );
        var many = catalog with
        {
            Classes = [ .. Enumerable.Range( 0, 250 ).Select( i => "class-" + i ) ]
        };
        const string large = header + "<p class='class-";
        // Typing offers completion only where a tag, closing tag, attribute name or value starts.
        foreach ( var offered in new[]
        {
            "<p>text <",
            "<p>text </",
            "<p ",
            "<p class=\"",
            "<p class='a ",
            "<p id='x'\n"
        }

        )
        {
            Assert.True( SourceCompletion.TypingOffersCompletion( offered ), "Typing does not offer completion after: " + offered );
        }

        foreach ( var silent in new[]
        {
            "",
            "<p>prose ",
            "<p>a / b/",
            "<!-- note ",
            "<!-- <",
            "<?xml ",
            "<!DOCTYPE ",
            "<p>quote \"",
            "<p class=",
            "<p>x</p>\n",
            "< "
        }

        )
        {
            Assert.False( SourceCompletion.TypingOffersCompletion( silent ), "Typing offers completion after: " + silent );
        }

        var bounded = SourceCompletion.Suggest( many, large, "Text/chapter.xhtml", large.Length, cancellationToken: TestContext.Current.CancellationToken )!;
        Assert.True( bounded is { Total: 250, Entries.Count: 200 } );
        return;
        void AssertOnlyCompletion( string markup, string expected ) => Assert.Equal( expected, Assert.Single( At( markup )!.Entries ).Text );

        SourceCompletionResult? At( string fragment )
        {
            var mark = fragment.IndexOf( '|' );
            var source = header + fragment.Replace( "|", "" );
            return SourceCompletion.Suggest( catalog, source, "Text/chapter.xhtml", header.Length + mark, cancellationToken: TestContext.Current.CancellationToken );
        }
    }

    // Issue #408 (55acb9b3): CSS is completed in stylesheets, style elements and style attributes; this protects the
    // exact replacement ranges, the values of a property, custom properties, local resources and selectors.
    [ Fact( DisplayName = "CSS completion offers properties, keywords, custom properties, at-rules, selectors and local resources in stylesheets, style elements and style attributes" ) ]
    public async Task SuggestsCss()
    {
        var page = new SourceCompletionCatalog( Elements: [ "p", "blockquote", "span" ],
            Attributes: [ "class", "id" ],
            Classes: [ "book-class", "lead" ],
            Paths: [ "Text/chapter.xhtml", "styles/site.css", "Images/cover.png", "Fonts/serif.otf" ],
            Targets: [ new( "Text/notes.xhtml", "note-1" ) ],
            Styles: [ ":root { --ink: #111; --paper-tone: white; } p { color: var(--ink); }" ] );
        var sheet = page with
        {
            Stylesheet = true
        };
        await Task.CompletedTask;
        // Property names replace exactly the word at the caret, and custom properties are offered beside them.
        Assert.True( Css( "p { text-al|ign: left }" )!.SequenceEqual( [ "4", "14", "text-align" ] ), "A property name is not completed over its exact word" );
        Assert.True( Css( "p { color: red; --|" )!.Skip( 2 ).SequenceEqual( [ "--ink", "--paper-tone" ] ), "Custom properties are not offered as property names" );
        Assert.True( Css( "p { | }" )!.Length - 2 == CssVocabulary.Properties.Length + 2 );
        // Values: the property's keywords and the global ones; unknown properties and free text offer nothing.
        Assert.True( Css( "p { text-align: j| }" )!.Skip( 2 ).SequenceEqual( [ "justify" ] )
            && Css( "p { TEXT-ALIGN : | }" )!.Contains( "center" )
            && Css( "p { break-before: i| }" )!.Skip( 2 ).SequenceEqual( [ "inherit", "initial" ] ) );
        Assert.True( Css( "p { text-indent: | }" ) is null && Css( "p { content: 'te|xt' }" ) is null && Css( "p { color: red } /* te| */" ) is null );
        Assert.True( Css( "p { color: var(--|) }" )!.Skip( 2 ).SequenceEqual( [ "--ink", "--paper-tone" ] )
            && Css( "p { margin: calc( 1em + var( --p| ) ) }" )!.Skip( 2 ).SequenceEqual( [ "--paper-tone" ] ) );
        // url() offers local resources relative to the stylesheet, inside or outside quotes, never the stylesheet itself.
        Assert.True( Css( "@font-face { src: url(../F|) }" )!.SequenceEqual( [ "22", "26", "../Fonts/serif.otf" ] )
            && Css( "p { background: url('../Im|ages/x.png') }" )!.SequenceEqual( [ "21", "36", "../Images/cover.png" ] ) );
        // Selectors: at-rules, classes, IDs and elements outside declaration blocks, also inside @media.
        Assert.True( Css( "@me|" )!.SequenceEqual( [ "0", "3", "@media" ] )
            && Css( "p.l| { }" )!.Skip( 2 ).SequenceEqual( [ "lead" ] )
            && Css( "#n| { }" )!.Skip( 2 ).SequenceEqual( [ "note-1" ] ) );
        Assert.True( Css( "@media print { .bo| }" )!.Skip( 2 ).SequenceEqual( [ "book-class" ] )
            && Css( "@media print { p { disp| } }" )!.Skip( 2 ).SequenceEqual( [ "display" ] )
            && Css( "a:ho| { }" ) is null );
        Assert.True( Css( "p { color: red } block|" )!.Skip( 2 ).SequenceEqual( [ "blockquote" ] ) );
        // The same grammar serves a style attribute (declarations only) and a style element in XHTML.
        const string head = "<html xmlns='http://www.w3.org/1999/xhtml'><head><style>";
        Assert.True( Css( head + "p { font-st| }</style></head><body/></html>", page, "Text/chapter.xhtml" )!.Skip( 2 ).SequenceEqual( [ "font-style" ] ) );
        Assert.True( Css( head + "</style></head><body><p style='font-style: it|'>x</p>", page, "Text/chapter.xhtml" )!.Skip( 2 ).SequenceEqual( [ "italic" ] )
            && Css( head + "</style></head><body><p style='disp|'>x</p>", page, "Text/chapter.xhtml" )!.Skip( 2 ).SequenceEqual( [ "display" ] )
            && Css( head + "</style></head><body><p cl|", page, "Text/chapter.xhtml" )!.Skip( 2 ).SequenceEqual( [ "class" ] ),
            "A style attribute or the markup after a style element is not completed" );
        // Typing in a stylesheet offers completion for an at-rule, a property start and a value, not in selectors or comments.
        foreach ( var offered in new[]
        {
            "@",
            "p { d",
            "p { color: red; -",
            "p { color: ",
            "@media print { p { m"
        }

        )
        {
            Assert.True( SourceCompletion.TypingOffersCompletion( offered, true ), "Typing CSS does not offer completion after: " + offered );
        }

        foreach ( var silent in new[]
        {
            "",
            "p",
            "p ",
            "p { color: r",
            "p { color: red } d",
            "/* @",
            "p { di",
            "p { margin: 0 "
        }

        )
        {
            Assert.False( SourceCompletion.TypingOffersCompletion( silent, true ), "Typing CSS offers completion after: " + silent );
        }

        return;
        string[]? Css( string css, SourceCompletionCatalog? catalog = null, string path = "styles/site.css" )
        {
            var mark = css.IndexOf( '|' );
            var result = SourceCompletion.Suggest( catalog ?? sheet, css.Replace( "|", "" ), path, mark, cancellationToken: TestContext.Current.CancellationToken );
            return result is null ? null : [ result.Start.ToString( CultureInfo.InvariantCulture ), result.End.ToString( CultureInfo.InvariantCulture ), .. result.Entries.Select( entry => entry.Text ) ];
        }
    }

    // Issue #408 (3bc29796): package, NCX, SVG and MathML sources and epub:type terms are completed from their own
    // vocabularies; this protects the prefixes in scope, the draft's manifest IDs and silence on malformed sources.
    [ Fact( DisplayName = "Completion offers package, NCX, SVG and MathML names with the prefixes in scope, manifest IDs from the draft, local resources and epub:type terms" ) ]
    public async Task SuggestsVocabulary()
    {
        await Task.CompletedTask;
        var catalog = new SourceCompletionCatalog( Elements: [ "p", "span", "svg" ],
            Attributes: [ "class", "id" ],
            Classes: [],
            Paths: [ "OEBPS/content.opf", "OEBPS/toc.ncx", "OEBPS/Text/chapter.xhtml", "OEBPS/Images/cover.png" ],
            Targets: [ new( "OEBPS/Text/chapter.xhtml", "start" ) ],
            Styles: [] );
        const string opf = "OEBPS/content.opf";
        const string package = "<package xmlns=\"http://www.idpf.org/2007/opf\" xmlns:dc=\"http://purl.org/dc/elements/1.1/\" version=\"3.0\">";
        const string manifest = package + "<manifest><item id=\"chapter\" href=\"Text/chapter.xhtml\"/><item id='ncx' href=\"toc.ncx\"/>";
        // #408 and #660. Before a namespace is typed, the extension selects the root even with mixed casing.
        Assert.True( Offered( "<|", "OEBPS/contents.OpF" ) is [ "package" ] );
        Assert.True( Offered( "<|", "OEBPS/toc.NCX" ) is [ "ncx" ] );
        Assert.True( Offered( "<|", "OEBPS/Images/cover.Svg" ) is [ "svg" ] );
        // Elements follow the package structure; Dublin Core is offered under the prefix that is in scope, or not at all.
        Assert.True( Offered( "<|", opf )!.SequenceEqual( [ "package" ] ), "An empty package document does not offer its root element" );
        Assert.True( Offered( package + "<|", opf )!.SequenceEqual( [ "collection", "guide", "manifest", "metadata", "spine" ] ), "The package children are wrong" );
        Assert.True( Offered( package + "<metadata><dc:t|", opf )!.SequenceEqual( [ "dc:title", "dc:type" ] ), "Dublin Core elements are not offered under their prefix" );
        Assert.True( Offered( "<package xmlns=\"http://www.idpf.org/2007/opf\"><metadata><|", opf )!.SequenceEqual( [ "link", "meta" ] ), "An undeclared namespace was offered" );
        Assert.True( Offered( "<opf:package xmlns:opf=\"http://www.idpf.org/2007/opf\"><|", opf )!.Contains( "opf:manifest" ), "A prefixed package does not prefix its children" );
        Assert.True( Offered( package + "<metadata></|", opf )!.SequenceEqual( [ "metadata" ] ), "The open element is not offered for closing" );
        // Attributes belong to the element, without those already written; values are the format's or the book's.
        var item = Offered( manifest + "<item id=\"x\" |", opf )!;
        Assert.True( item.Contains( "href" )
            && item.Contains( "media-type" )
            && item.Contains( "properties" )
            && !item.Contains( "id" )
            && !item.Contains( "idref" ),
            "The item attributes are wrong: " + string.Join( " ", item ) );
        Assert.True( Offered( "<package |", opf )!.Contains( "unique-identifier" ), "A root without its namespace yet has no attributes" );
        Assert.True( Offered( manifest + "<item media-type=\"image/|", opf )!.SequenceEqual( [ "image/gif", "image/jpeg", "image/png", "image/svg+xml", "image/webp" ] ), "Media types are not offered" );
        Assert.True( Offered( manifest + "<item properties=\"nav co|", opf )!.SequenceEqual( [ "cover-image" ] ), "A token list does not complete its last token" );
        Assert.True( Offered( manifest + "<item href=\"|", opf )!.SequenceEqual( [ "Images/cover.png", "Text/chapter.xhtml", "toc.ncx" ] ), "Resources are not offered relative to the package, without the package itself" );
        Assert.True( Offered( manifest + "</manifest><spine toc=\"|\"><itemref idref=\"\"/>", opf )!.SequenceEqual( [ "chapter", "ncx" ] ), "The manifest IDs of the draft are not offered for the spine" );
        Assert.True( Offered( manifest + "</manifest><spine><itemref idref=\"ch|\"/>", opf )!.SequenceEqual( [ "chapter" ] )
            && Offered( manifest + "</manifest><spine><itemref linear='|'/>", opf )!.SequenceEqual( [ "no", "yes" ] ), "The itemref values are wrong" );
        Assert.True( Offered( manifest + "<item unknown=\"|", opf ) is null
            && Offered( manifest + "<item id=\"a\" h|ref=\"x\"", opf )!.SequenceEqual( [ "href" ] ), "An unknown attribute offered values, or a name is not completed over its word" );
        // The NCX links its content to documents and their fragment targets.
        const string ncx = "<ncx xmlns=\"http://www.daisy.org/z3986/2005/ncx/\" version=\"2005-1\"><navMap><navPoint id=\"n1\">";
        Assert.True( Offered( ncx + "<|", "OEBPS/toc.ncx" )!.SequenceEqual( [ "content", "navLabel", "navPoint" ] ), "The navPoint children are wrong" );
        Assert.True( Offered( ncx + "<content src=\"Text/|", "OEBPS/toc.ncx" )!.SequenceEqual( [ "Text/chapter.xhtml", "Text/chapter.xhtml#start" ] ), "NCX content does not offer documents and their targets" );
        // SVG and MathML inside XHTML use their own vocabulary; XHTML around them keeps the profile's.
        const string page = "<html xmlns=\"http://www.w3.org/1999/xhtml\" xmlns:epub=\"http://www.idpf.org/2007/ops\"><body>";
        const string chapter = "OEBPS/Text/chapter.xhtml";
        const string svg = page + "<svg xmlns=\"http://www.w3.org/2000/svg\">";
        const string math = page + "<m:math xmlns:m=\"http://www.w3.org/1998/Math/MathML\"";
        Assert.True( Offered( svg + "<re|", chapter )!.SequenceEqual( [ "rect" ] ), "SVG elements are not offered inside XHTML" );
        Assert.True( Offered( svg + "<rect fill-rule=\"|", chapter )!.SequenceEqual( [ "evenodd", "nonzero" ] ), "SVG attribute values are not offered" );
        Assert.True( Offered( svg + "<image href=\"../Im|", chapter )!.SequenceEqual( [ "../Images/cover.png" ] ), "An SVG image does not offer local resources" );
        Assert.True( Offered( math + "><m:mf|", chapter )!.SequenceEqual( [ "m:mfrac" ] ), "MathML elements are not offered under their prefix" );
        // #722: annotations stay available to authors while legacy print fallbacks stay out of completion.
        Assert.Contains( "m:annotation-xml", Offered( math + "><m:ann|", chapter )! );
        Assert.Contains( "m:mrow", Offered( math + "><m:mr|", chapter )! );
        Assert.True( Offered( math + " dis|", chapter )!.SequenceEqual( [ "display", "displaystyle" ] ), "MathML attributes are not offered" );
        Assert.True( Offered( page + "<p><s|", chapter ) is { } inline && inline.Contains( "span" ) && !inline.Contains( "stop" ), "XHTML completion changed" );
        Assert.True( Offered( page + "<section epub:type=\"chapter foot|", chapter )!.SequenceEqual( [ "footnote", "footnotes" ] ), "epub:type terms are not offered as a token list" );
        Assert.True( Offered( page + "<section type=\"|", chapter ) is null
            && Offered( page + "<x:y xmlns:x=\"urn:unknown\"><|", chapter ) is null, "An unknown vocabulary or attribute offered suggestions" );
        // Malformed and partial sources stay silent instead of guessing.
        Assert.True( Offered( package + "<manifest></spine><|", opf ) is null
            && Offered( package + "<!-- <|", opf ) is null, "Malformed XML or a comment offered suggestions" );
        return;
        string[]? Offered( string source, string path )
        {
            var mark = source.IndexOf( '|' );
            return SourceCompletion.Suggest( catalog, source.Replace( "|", "" ), path, mark, cancellationToken: TestContext.Current.CancellationToken )?.Entries.Select( entry => entry.Text ).ToArray();
        }
    }
}
