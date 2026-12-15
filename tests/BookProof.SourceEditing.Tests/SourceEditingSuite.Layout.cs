using System.Xml;

namespace Vipl.BookProof.SourceEditing.Tests;

internal sealed partial class SourceEditingSuite
{
    // The layout checks moved from the integrated Core suite (CoreSuite.WorkspaceAndSource.cs and CoreSuite.Persistence.cs)
    // together with the fold and pair analysis, which this package owns since the owner direction of 2026-12-15 under #644
    // (a module owns its whole domain and its tests). The assertions are unchanged.
    private async Task LayoutChecks()
    {
        // Issue #173 (CODE-02): the source editor folds and matches tags; this protects multiline XML folds and paired
        // names through quotes, namespaces, comments and CRLF.
        await Test( "Source layout maps multiline XML folds and exact paired names through quotes namespaces comments and CRLF",
            () =>
            {
                const string text = "<r xmlns:q='urn:q'>\r\n<q:p a='>'>\n<!-- <fake/> -->text<![CDATA[<fake>]]></q:p>\r<x/>\n</r>";
                var result = SourceLayout.Analyze( text );
                Check( result.Folds.Count == 2 && result.Pairs.Count == 2 && !result.Truncated );
                var start = text.IndexOf( "<q:p", StringComparison.Ordinal ) + 1;
                var close = text.IndexOf( "</q:p>", StringComparison.Ordinal ) + 2;
                Check( result.MatchAt( start ) == new SourceSpan( close, 3 ) && result.MatchAt( close ) == new SourceSpan( start, 3 ) );
                Check( result.PairAt( text.IndexOf( "fake", StringComparison.Ordinal ) ) is null );
                var namespacedFold = result.Folds.Single( fold => fold.Label == "q:p" );
                Check( text.Substring( namespacedFold.Offset, namespacedFold.Length ) == "\n<!-- <fake/> -->text<![CDATA[<fake>]]>" && result.Folds.All( fold => fold.Offset >= 0 && fold.Offset + fold.Length <= text.Length ) );
                var rejected = false;
                try
                {
                    SourceLayout.Analyze( "<r>\n<p></r>" );
                }
                catch ( XmlException )
                {
                    rejected = true;
                }
                Check( rejected );
                return Task.CompletedTask;
            } );
        // Issue #173 (CODE-02): the source editor matches brackets; this protects CSS delimiters that ignore escaped
        // text, comments, strings and URL payloads and never pair mismatched brackets.
        await Test( "Source layout CSS delimiters exclude escaped text comments strings and URL payloads and avoid mismatched pairs",
            () =>
            {
                const string css = "/* { ignored } */\n.x {\n content:'{} [()]';\n color:rgb(1,2,3);\n &[data='('] { x:y; }\n background:url(images/a{b}[c].png);\n escaped\\{name:1;\n}";
                var result = SourceLayout.Analyze( css, true );
                Check( result.Pairs.Count == 5 && result.Folds.Count == 1, "CSS pairs: " + result.Pairs.Count );
                var start = css.IndexOf( ".x {", StringComparison.Ordinal ) + 3;
                Check( result.MatchAt( start ) == new SourceSpan( css.LastIndexOf( '}' ), 1 ) );
                Check( result.PairAt( css.IndexOf( "{b}", StringComparison.Ordinal ) ) is null );
                Check( result.PairAt( css.IndexOf( "{}", StringComparison.Ordinal ) ) is null );
                Check( SourceLayout.Analyze( ".x{[)}", true ).Pairs.Count == 0 );
                Check( SourceLayout.Analyze( ".x{ content:'unclosed {}", true ).Pairs.Count == 0 );
                Check( SourceLayout.Analyze( ".x{ /* unclosed {}", true ).Pairs.Count == 0 );
                var url = css.IndexOf( "url(", StringComparison.Ordinal ) + 3;
                Check( result.MatchAt( url ) == new SourceSpan( css.IndexOf( ");", url, StringComparison.Ordinal ), 1 ) );
                return Task.CompletedTask;
            } );
        // Issue #173 (CODE-02): this protects the bounded storage of folds and pairs and the cancellation of the analysis.
        // It is the analysis half of the Core check "Source layout bounds region storage cancels work and restores
        // resource-local editing preferences"; the workspace half stays in CoreSuite.WorkspaceAndSource.cs.
        await Test( "Source layout bounds region storage and cancels work",
            () =>
            {
                var large = "<r>" + string.Concat( Enumerable.Repeat( "<p>\ntext\n</p>", SourceLayout.MaximumRegions + 5 ) ) + "</r>";
                var result = SourceLayout.Analyze( large );
                Check( result is { Truncated: true, Folds.Count: SourceLayout.MaximumRegions, Pairs.Count: SourceLayout.MaximumRegions } );
                Canceled( () => SourceLayout.Analyze( large, ct: new CancellationToken( true ) ) );
                return Task.CompletedTask;
            } );
        // Introduced by commit 3f7c027b ("Route every remaining visible caption through a localization catalog"); no issue
        // is recorded for it. Pair kinds stay invariant names, and the caption of a CSS fold comes from the catalog, which
        // is the package's own (SourceEditingText) since #644.
        await Test( "Source layout names pair kinds invariantly and labels a CSS fold from the catalog",
            () =>
            {
                var xml = SourceLayout.Analyze( "<html>\n<body>\n<p>x</p>\n</body>\n</html>" );
                Check( xml.Pairs.Count > 0 && xml.Pairs.All( pair => pair.Kind == SourceBracketKind.XmlTag ) );
                var css = SourceLayout.Analyze( ".a {\n  color: red;\n}\n", true );
                Check( css.Pairs.All( pair => pair.Kind == SourceBracketKind.CssDelimiter ) && css.Folds.Single().Label == SourceEditingText.CssBlockFold );
                return Task.CompletedTask;
            } );
    }
}
