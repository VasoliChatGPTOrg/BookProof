using System.Collections.Immutable;
using Xunit;

namespace Vipl.BookProof.Findings.Tests;

// #421 ("Accessibility (reading order, semantics, language, alt text, contrast, audit and exact navigation)"): the audit reports text whose colors the
// book states with less contrast than WCAG 2, criterion 1.4.3, asks for, at the exact element, and reports nothing whose contrast it cannot know.
public sealed partial class FindingsSuite
{
    private static ImmutableArray<AccessibilityFinding> ContrastFindings( string css, string body )
    {
        var source = $"<html xmlns='http://www.w3.org/1999/xhtml' lang='en'><head><title>Contrast</title><link rel='stylesheet' href='../styles/book.css'/></head><body>{body}</body></html>";
        var findings = AccessibilityAudit.Run( [ ( "text/one.xhtml", source ) ], null, null, new Dictionary<string, string>
        {
            [ "styles/book.css" ] = css
        }, TestContext.Current.CancellationToken );
        Assert.All( findings, finding => Assert.StartsWith( "<", source.Substring( finding.Offset, finding.Length ), StringComparison.Ordinal ) );
        return [ .. findings.Where( finding => finding.Rule == AccessibilityRule.LowContrast ) ];
    }

    [ Fact( DisplayName = "Text with too little contrast is reported once for each pair of colors, at the first element that shows it" ) ]
    public void ReportsLowContrast()
    {
        const string first = "<p class='pale' id='first'>";
        const string body = "<p>Plain</p>" + first + "Pale</p><p class='pale'>Pale again</p><div class='dark'><p>Black on navy</p></div>";
        var findings = ContrastFindings( ".pale { color: #999 } .dark { background: navy }", body );
        Assert.Equal( [ "#999999 / #FFFFFF · 2.84:1 < 4.5:1 · ×2", "#000000 / #000080 · 1.31:1 < 4.5:1 · ×1" ], findings.Select( finding => finding.Evidence ) );
        Assert.All( findings, finding => Assert.Equal( ( AccessibilitySeverity.Warning, "text/one.xhtml" ), ( finding.Severity, finding.Path ) ) );
        Assert.Equal( first.Length, findings[ 0 ].Length );
    }

    [ Fact( DisplayName = "Contrast follows the cascade, the inherited colors and the size of the text" ) ]
    public void ContrastFollowsTheCascade()
    {
        CheckContrast( 1, """
        p { color: #333 } p.x { color: #999 } p { color: #333 } | <p class='x'>More specific rule</p>
        p { color: #333 } | <p style='color: #999'>Style attribute</p>
        div { color: #999 } | <div><p><em>Inherited</em></p></div>
        div { background: #222 } p { background: none } | <div><p>The background of the parent shows through</p></div>
        p { color: #888; font-size: 16px } | <p>Small text needs 4.5</p>
        p { color: #aaa; font-size: 24px } | <p>Large text without 3</p>
        p { color: #888 } .big { font-size: 32px } | <div class='big'><p>Large by its parent</p></div><div><p>Small</p></div>
        p { color: #333 } | <style>p { color: #999 }</style><p>A stylesheet after the link</p>
        """ );
        CheckContrast( 0, """
        p { color: #999 } p { color: #333 } | <p>Later rule</p>
        p { color: #333 !important } | <p style='color: #999'>Important rule</p>
        div { color: #fff; background-color: #222 } | <div><p>White on dark</p></div>
        div { background: #222 } p { background: #fff } | <div><p>Black on white again</p></div>
        p { color: #888; font-size: 24px } | <p>Large text needs 3</p>
        p { color: #888; font-size: 19px; font-weight: bold } | <p>Large bold text needs 3</p>
        """ );
    }

    // What the audit does not know it does not report: the message of the audit says so.
    [ Fact( DisplayName = "Text whose contrast is not known, or that no reader sees, has no contrast finding" ) ]
    public void UnknownContrastIsNotReported() => CheckContrast( 0, """
         | <p>No colors</p>
        div { color: #999; background: #fff url(paper.png) } | <div>Over an image</div>
        p { color: rgba(0, 0, 0, .3) } | <p>See-through text</p>
        div { background: rgba(0, 0, 0, .8) } | <div>See-through background</div>
        p { opacity: .5; color: #333 } | <p>See-through element</p>
        p { color: #999; display: none } | <p>Hidden</p>
        p { color: #999 } | <p hidden='hidden'>Hidden</p><p> </p><p><img src='a.png' alt='No text'/></p>
        body { background: navy } | <a href='#x'>The reading system colors its links</a>
        @media (prefers-color-scheme: dark) { p { color: #eee } } | <p>Only for a dark theme</p>
        @import 'dark.css'; p { color: #fff } | <p>The background can stand in the import</p>
        p { color: #fff } | <link rel='stylesheet' href='missing.css'/><p>The background can stand in the missing stylesheet</p>
        p { color: #fff } | <link rel='stylesheet' href='https://example.org/dark.css'/><p>The background can stand on a server</p>
        p { color: #333 } | <style media='print'>p { color: #999 }</style><p>Only for paper</p>
        """ );

    /// <summary>Checks the number of contrast findings of each case, a stylesheet and a body on one line.</summary>
    private static void CheckContrast( int expected, string cases )
    {
        foreach ( var parts in cases.Split( '\n' ).Select( line => line.Split( '|' ) ) )
        {
            Assert.True( expected == ContrastFindings( parts[ 0 ], parts[ 1 ] ).Length, string.Join( "with", parts ) );
        }
    }
}
