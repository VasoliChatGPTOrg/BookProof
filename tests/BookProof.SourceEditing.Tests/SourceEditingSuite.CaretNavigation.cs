using System.Xml;
using Xunit;

namespace Vipl.BookProof.SourceEditing.Tests;

public sealed partial class SourceEditingSuite
{

    // Issue #170 (CODE-08): the source editor goes to a line and a matching tag; this protects exact lines, Unicode
    // and paired XML tags without modifying the source.
    [ Fact( DisplayName = "Source navigation resolves exact lines Unicode and paired XML tags without modifying source" ) ]
    public void NavigateSource()
    {
        const string text = "<r>\r\n<p title='>'>😀<b>text</b></p>\r<x/>\n</r>";
        Assert.Equal( 5, SourceNavigation.AtLine( text, 2 ).Offset );
        Assert.True( SourceNavigation.AtLine( text, 2, 15 ).Column == 14, "Caret must not split an emoji scalar" );
        Assert.True( SourceNavigation.AtLine( text, 3 ).Offset == text.IndexOf( "<x/>", StringComparison.Ordinal ) );
        foreach ( var position in new[]
        {
            ( 0, 1 ),
            ( 5, 1 ),
            ( 1, 99 )
        }

        )
        {
            var rejected = false;
            try
            {
                SourceNavigation.AtLine( text, position.Item1, position.Item2 );
            }
            catch ( InvalidDataException )
            {
                rejected = true;
            }

            Assert.True( rejected );
        }

        var open = text.IndexOf( "<p", StringComparison.Ordinal );
        var close = text.IndexOf( "</p>", StringComparison.Ordinal );
        var paired = SourceCaretNavigation.MatchingTag( text, open + 3, ct: TestContext.Current.CancellationToken );
        Assert.True( paired.Range == new SourceSpan( close, 4 ) && paired.Name == "p" );
        Assert.True( SourceCaretNavigation.MatchingTag( text, close, ct: TestContext.Current.CancellationToken ).Range == new SourceSpan( open, text.IndexOf( "😀", StringComparison.Ordinal ) - open ) );
        var empty = SourceCaretNavigation.MatchingTag( text, text.IndexOf( "<x/>", StringComparison.Ordinal ), ct: TestContext.Current.CancellationToken );
        Assert.True( empty.Empty && text.Substring( empty.Range.Offset, empty.Range.Length ) == "<x/>" );
        const string nested = "<q:r xmlns:q='urn:test'><!-- <bad/> --><![CDATA[<bad/>]]><q:r>x</q:r></q:r>";
        var target = SourceCaretNavigation.MatchingTag( nested, nested.IndexOf( ">x<", StringComparison.Ordinal ) + 1, ct: TestContext.Current.CancellationToken );
        Assert.True( target.Name == "q:r" && nested.Substring( target.Range.Offset, target.Range.Length ) == "</q:r>" );
        var invalid = false;
        try
        {
            SourceCaretNavigation.MatchingTag( "<r><b></r>", 3, ct: TestContext.Current.CancellationToken );
        }
        catch ( XmlException )
        {
            invalid = true;
        }

        Assert.True( invalid );
        Canceled( () => SourceCaretNavigation.MatchingTag( text, 0, new CancellationToken( true ) ) );
    }

    // Issue #170 (CODE-08): the source editor navigates to referenced resources; this protects parsed XML, HTML and
    // CSS references instead of lookalikes in comments or strings.
    [ Fact( DisplayName = "Source navigation parses XML HTML and CSS references rather than comment or string lookalikes" ) ]
    public void NavigateChangedSource()
    {
        const string xml = "<r>\r\n<a href = 'next.xhtml?x=1&amp;y=2#n' title='>'>go</a><!-- href='fake' --></r>";
        var link = SourceCaretNavigation.ReferenceAt( xml, xml.IndexOf( "next", StringComparison.Ordinal ), ct: TestContext.Current.CancellationToken );
        Assert.True( link.Value == "next.xhtml?x=1&y=2#n" && xml.Substring( link.Range.Offset, link.Range.Length ) == "next.xhtml?x=1&amp;y=2#n" );
        const string html = "<HTML><body><A HREF=next.xhtml#p>next<script>const x=\"href='fake'\";</script>";
        Assert.Equal( "next.xhtml#p", SourceCaretNavigation.ReferenceAt( html, html.IndexOf( "next.xhtml", StringComparison.Ordinal ), html: true, ct: TestContext.Current.CancellationToken ).Value );
        const string css = "/* url(fake) */ a{content:'url(fake)';background:url( '../images/a b.png' )} @import \"theme.css\";";
        Assert.Equal( "../images/a b.png", SourceCaretNavigation.ReferenceAt( css, css.IndexOf( "../images", StringComparison.Ordinal ), css: true, ct: TestContext.Current.CancellationToken ).Value );
        Assert.Equal( "theme.css", SourceCaretNavigation.ReferenceAt( css, css.IndexOf( "theme.css", StringComparison.Ordinal ), css: true, ct: TestContext.Current.CancellationToken ).Value );
        foreach ( var tuple in new[]
        {
            ( "<r xml:base='other/'><a href='next'/></r>", "next", false, false ),
            ( "<a href='one' href='two'>x", "one", false, true ),
            ( css, "fake", true, false ),
            ( html, "fake", false, true ),
            ( "a{background:url(a\\20 b.png)}", "a\\20", true, false )
        }

        )
        {
            var rejected = false;
            try
            {
                SourceCaretNavigation.ReferenceAt( tuple.Item1, tuple.Item1.IndexOf( tuple.Item2, StringComparison.Ordinal ), tuple.Item3, tuple.Item4, ct: TestContext.Current.CancellationToken );
            }
            catch ( InvalidDataException )
            {
                rejected = true;
            }

            Assert.True( rejected, tuple.Item1 );
        }
    }

    // #170, #650. Keep both CSS reference kinds and their values from the persistence and semantic analysis suites.
    [ Fact( DisplayName = "Source navigation distinguishes CSS imports from resource URLs" ) ]
    public void DistinguishesCssReferences()
    {
        const string css = "@import \"base.css\";\np { background: url(paper.png) }";
        var import = SourceCaretNavigation.ReferenceAt( css, css.IndexOf( "base", StringComparison.Ordinal ) + 1, css: true, ct: TestContext.Current.CancellationToken );
        var image = SourceCaretNavigation.ReferenceAt( css, css.IndexOf( "paper", StringComparison.Ordinal ) + 1, css: true, ct: TestContext.Current.CancellationToken );
        Assert.Equal( "base.css", import.Value );
        Assert.Equal( "@import", import.Kind );
        Assert.Equal( "paper.png", image.Value );
        Assert.Equal( "url", image.Kind );
    }
}
