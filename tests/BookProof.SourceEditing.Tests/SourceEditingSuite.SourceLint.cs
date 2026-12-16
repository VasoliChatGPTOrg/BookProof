using System.Xml;
using Vipl.BookProof.Core.Localization;

namespace Vipl.BookProof.SourceEditing.Tests;

// #650 and #667. Preserve the original CoreSuite.SourceLintChecks cases and assertions with their owner.
internal sealed partial class SourceEditingSuite
{
    private async Task SourceLintChecks()
    {
        await Test( "Source lint reports every recoverable CSS syntax error and unknown declaration in order, but not vendor or custom properties",
            async () =>
            {
                var session = new EditingSession();
                session.SetBook( BookSide.Revision, await ResourceBook() );
                var css = session.Open( BookSide.Revision, "theme.css" );
                const string draft = "p { colr: red; -webkit-hyphens: auto; --accent: blue; hyphens: auto; }\nh1 { color: red; ; }\nh2 { margin: 1em }} em { font-weight: bold }";
                session.UpdateDraft( css, draft );
                var findings = SourceLint.Analyze( css, session.Project.After );
                Console.WriteLine( "  lint: " + string.Join( " | ",
                    findings.Items.Select( item => $"{item.Severity} {item.Rule} {item.Line}:{item.Column} '{draft.Substring( item.Offset, item.Length )}'" ) ) );
                Check( findings.Items.Any( item => item.Severity == SourceDiagnosticSeverity.Warning && draft.Substring( item.Offset, item.Length ) == "colr" )
                       && findings.Items.All( item => !draft.Substring( item.Offset, item.Length ).StartsWith( '-' ) )
                       && findings.Items.Select( item => item.Offset ).SequenceEqual( findings.Items.Select( item => item.Offset ).Order() ) && !findings.Truncated,
                    "The CSS findings were not the unknown property and the syntax errors in order" );
                Check( css.Diagnostic is null || findings.Items[ 0 ] == css.Diagnostic || findings.Items.Contains( css.Diagnostic ), "The authoritative syntax error was not among the findings" );
            } );

        await Test( "Source lint reports duplicate IDs, missing link targets and embedded CSS in well-formed XHTML, and only the syntax error in malformed XHTML",
            async () =>
            {
                var session = new EditingSession();
                session.SetBook( BookSide.Revision, await ResourceBook() );
                var page = session.Open( BookSide.Revision, "book.xhtml" );
                var lead = page.Draft[ .. page.Draft.IndexOf( "<body", StringComparison.Ordinal ) ];
                var draft = lead.Replace( "</head>", "<style>p { colr: red }</style></head>", StringComparison.Ordinal )
                            + "<body><p id='a'>One</p><p id='a'>Two</p><a href='#a'>ok</a><a href='#missing'>no</a><a href='theme.css'>css</a><a href='gone.xhtml'>gone</a><a href='https://example.org/x'>web</a></body></html>";
                session.UpdateDraft( page, draft );
                var findings = SourceLint.Analyze( page, session.Project.After );
                Check( findings.Items.Select( item => ( item.Rule, item.Severity, Text( item ) ) ).SequenceEqual( [
                    ( ErrorText.CssLintRule, SourceDiagnosticSeverity.Warning, "colr" ),
                    ( ErrorText.DuplicateIdRule, SourceDiagnosticSeverity.Error, "a" ),
                    ( ErrorText.BrokenLinkRule, SourceDiagnosticSeverity.Warning, "#missing" ),
                    ( ErrorText.BrokenLinkRule, SourceDiagnosticSeverity.Warning, "gone.xhtml" ) ] )
                       && page.Diagnostic is null,
                    "The XHTML lint findings were wrong: " + string.Join( " | ", findings.Items.Select( item => $"{item.Rule} {Text( item )}" ) ) );

                session.UpdateDraft( page, draft.Replace( "</p><p id='a'>", "<p id='a'>", StringComparison.Ordinal ) );
                var malformed = SourceLint.Analyze( page, session.Project.After );
                Check( page.Diagnostic is not null && malformed.Items.SequenceEqual( [ page.Diagnostic ] ), "Malformed XHTML reported more than its authoritative syntax error" );

                var many = lead + "<body>" + string.Concat( Enumerable.Range( 0, SourceLint.MaximumFindings + 5 ).Select( _ => "<p id='same'>x</p>" ) ) + "</body></html>";
                session.UpdateDraft( page, many );
                var bounded = SourceLint.Analyze( page, session.Project.After );
                Check( bounded.Items.Length == SourceLint.MaximumFindings && bounded.Truncated && bounded.Draft == many, "The findings were not bounded with the cut reported" );
                return;
                string Text( SourceDiagnostic item ) => draft.Substring( item.Offset, item.Length );
            } );
    }

    // #654: moved from CoreSuite.SourceTransforms with the source formatting and cleanup engines.
    private async Task SourceFormattingChecks()
    {
        await Test( "Safe source formatting preserves mixed text opaque XML sections and selection offsets",
            () =>
            {
                const string source = "<?xml version='1.0'?>\r\n<html xmlns='http://www.w3.org/1999/xhtml' xmlns:c='urn:custom'><head><title>Format</title></head><body><p id='p' class='body'>A <em title='1 > 0' data-x='yes'>word</em> &amp; text.</p><!-- <fake a='1' b='2'> --><c:box id='box' data-a='x'><![CDATA[<fake a='1' b='2'>]]></c:box></body></html>";
                var result = SourceFormatting.FormatXhtml( source );
                Check( result.Edits.Count > 0 && result.Text.Contains( "\r\n  xmlns=" ) );
                var word = source.IndexOf( "word", StringComparison.Ordinal );
                Check( result.Text.Substring( result.MapOffset( word ), 4 ) == "word" );
                var attribute = source.IndexOf( "1 > 0", StringComparison.Ordinal );
                Check( result.Text.Substring( result.MapOffset( attribute ), 5 ) == "1 > 0" );
                Check( result.Text.Contains( "<!-- <fake a='1' b='2'> -->" ) && result.Text.Contains( "<![CDATA[<fake a='1' b='2'>]]>" ) );
                Check( SourceFormatting.FormatXhtml( result.Text ).Edits.Count == 0 );
                try
                {
                    SourceFormatting.FormatXhtml( "<html" );
                    throw new CheckFailedException( "Formatted invalid source" );
                }
                catch ( XmlException )
                {
                }
                return Task.CompletedTask;
            } );
        await Test( "Configured source formatting preserves whitespace-sensitive XHTML and CSS tokens",
            () =>
            {
                const string prose = "<p>Do not change whitespace in this paragraph because its author style inherits a whitespace-sensitive mode.</p>";
                const string xhtml = "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Styles</title><style>body { white-space: pre-wrap; }</style></head>"
                                     + "<body>" + prose + "</body></html>";
                var options = new SourceLineFormat( 48, 3 );
                Check( SourceFormatting.FormatLongXhtml( xhtml, 0, xhtml.Length, options ).Text.Contains( prose, StringComparison.Ordinal ) );

                const string url = "url('images/some-long-source-image-name;raw.png')";
                const string css = ".demo{background-image:" + url + ";color:red;outline:0;opacity:1}";
                var formatted = SourceFormatting.FormatLongCss( css, options );
                Check( formatted.Text.Contains( url, StringComparison.Ordinal ) && formatted.Text.Contains( "\n   color:red", StringComparison.Ordinal ) );
                Check( SourceFormatting.FormatLongCss( formatted.Text, options ).Edits.Count == 0 );
                return Task.CompletedTask;
            } );
        // Introduced by 3678ce7f "Preview opt-in HTML cleanup before editing source drafts" (no issue cited): cleanup
        // previews list the exact opt-in source edits and change neither text nor foreign markup.
        await Test( "Cleanup previews enumerate exact opt-in source edits without changing text or foreign markup",
            () =>
            {
                const string source = "<?xml version='1.0'?>\r\n<html xmlns='http://www.w3.org/1999/xhtml' xmlns:c='urn:custom'><head><title>Clean</title></head><body><p class='  '>Čć <b class='x x y'>bold <i>italic</i></b> &amp; text.</p><c:b class='x x'>foreign</c:b><!-- <b class='x x'> --> <![CDATA[<b>raw</b>]]></body></html>";
                var none = SourceCleanup.Preview( source, new( false ) );
                Check( none is { After: source, Changes.Count: 0 } );
                var empty = SourceCleanup.Preview( source, new() );
                Check( empty.Changes.Count == 1 && !empty.After.Contains( "class='  '" ) && empty.After.Contains( "<b class='x x y'>" ) );
                var all = SourceCleanup.Preview( source, new( true, true, true ) );
                Check( all.Changes.Count == 6 && all.After.Contains( "<strong class='x y'>bold <em>italic</em></strong>" ) );
                Check( all.After.Contains( "<c:b class='x x'>foreign</c:b>" ) && all.After.Contains( "<!-- <b class='x x'> -->" ) && all.After.Contains( "<![CDATA[<b>raw</b>]]>" ) );
                var word = source.IndexOf( "italic", StringComparison.Ordinal );
                Check( all.After.Substring( all.MapOffset( word ), 6 ) == "italic" );
                Check( SourceCleanup.Preview( all.After, new( true, true, true ) ).Changes.Count == 0 );
                const string namespaced = "<h:html xmlns:h='http://www.w3.org/1999/xhtml'><h:head/><h:body><h:b id='x'>Č</h:b></h:body></h:html>";
                Check( SourceCleanup.Preview( namespaced, new( false, false, true ) ).After.Contains( "<h:strong id='x'>Č</h:strong>" ) );
                try
                {
                    SourceCleanup.Preview( "<html", new() );
                    throw new CheckFailedException( "Cleaned malformed source" );
                }
                catch ( XmlException )
                {
                }
                return Task.CompletedTask;
            } );
        // Introduced by 464488f1 "Add conservative source wrap unwrap and rename commands" (no issue cited): structural
        // source commands preserve ranges, identities and Unicode and reject unsafe boundaries.
    }
}
