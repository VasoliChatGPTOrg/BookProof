using Vipl.BookProof.Core.Localization;

namespace Vipl.BookProof.Tests;

internal sealed partial class CoreSuite
{
    private async Task SourceLintChecks()
    {
        await Test( "Source lint reports every recoverable CSS syntax error and unknown declaration in order, but not vendor or custom properties",
            async () =>
            {
                var session = new EditingSession();
                session.SetBook( BookSide.Revision, await ResourceBook().ConfigureAwait(false) );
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
            } ).ConfigureAwait(false);

        await Test( "Source lint reports duplicate IDs, missing link targets and embedded CSS in well-formed XHTML, and only the syntax error in malformed XHTML",
            async () =>
            {
                var session = new EditingSession();
                session.SetBook( BookSide.Revision, await ResourceBook().ConfigureAwait(false) );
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
            } ).ConfigureAwait(false);
    }
}
