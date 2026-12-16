namespace Vipl.BookProof.Findings.Tests;

// #650 and #667. Preserve the original CoreSuite.AccessibilityAuditChecks cases and assertions with their owner.
internal sealed partial class FindingsSuite
{
    private const string AccessibleChapter = "<html xmlns='http://www.w3.org/1999/xhtml' xmlns:svg='http://www.w3.org/2000/svg' lang='en'><head><title>A</title></head><body>"
        + "<h1>Part</h1><h3>Deep</h3><h3>Deep</h3><h2> </h2>"
        + "<p><img src='a.png'/><img src='b.png' alt=''/><img src='c.png' role='presentation'/></p>"
        + "<svg xmlns='http://www.w3.org/2000/svg'><circle r='1'/></svg><svg xmlns='http://www.w3.org/2000/svg'><title>Named</title></svg>"
        + "<p><a href='#x'></a><a href='#y'>Text</a><a href='#z'><img src='d.png' alt='Map'/></a></p>"
        + "<table><tr><td>1</td></tr></table><table><tr><th>H</th></tr></table></body></html>";

    private async Task AccessibilityAuditChecks()
    {
        await Test( "The accessibility audit finds each missing language, alternative, name, heading and header at its exact start tag and exempts decorative and named content",
            () =>
            {
                var plain = AccessibleChapter.Replace( " lang='en'", "", StringComparison.Ordinal );
                var findings = AccessibilityAudit.Run( [ ( "one.xhtml", AccessibleChapter ), ( "two.xhtml", "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>B</title></head><body><h5>Late</h5></body></html>" ) ],
                    "package.opf", null );
                Check( Count( AccessibilityRule.MissingBookLanguage ) == 1 && Count( AccessibilityRule.MissingDocumentLanguage ) == 1
                                                                           && findings.Single( finding => finding.Rule == AccessibilityRule.MissingDocumentLanguage ).Path == "two.xhtml",
                    "The book and document languages were not checked" );
                Check( Count( AccessibilityRule.ImageWithoutAlternative ) == 1 && Count( AccessibilityRule.SvgWithoutName ) == 1 && Count( AccessibilityRule.LinkWithoutText ) == 1
                       && Count( AccessibilityRule.TableWithoutHeaders ) == 1,
                    "Decorative, named or labelled content was reported, or missing content was not: " + string.Join( ", ", findings.Select( finding => finding.Rule ) ) );
                Check( Count( AccessibilityRule.EmptyHeading ) == 1 && Count( AccessibilityRule.DuplicateHeading ) == 1 && Count( AccessibilityRule.SkippedHeadingLevel ) == 2,
                    "Headings were not checked in reading order across documents: " + string.Join( ", ", findings.Select( finding => $"{finding.Rule} {finding.Evidence}" ) ) );

                var image = findings.Single( finding => finding.Rule == AccessibilityRule.ImageWithoutAlternative );
                Check( AccessibleChapter.Substring( image.Offset, image.Length ) == "<img src='a.png'/>" && image.Evidence == "a.png", "The image finding did not name its exact element" );
                Check( AccessibilityAudit.Run( [ ( "one.xhtml", AccessibleChapter ) ], "package.opf", "en" ).All( finding => finding.Rule != AccessibilityRule.MissingBookLanguage )
                       && AccessibilityAudit.Run( [ ( "one.xhtml", plain ) ], null, null ).Count( finding => finding.Rule == AccessibilityRule.MissingDocumentLanguage ) == 1,
                    "A declared book language was reported, or an HTML document without one was not" );
                return Task.CompletedTask;
                int Count( AccessibilityRule rule ) => findings.Count( finding => finding.Rule == rule );
            } );
    }
}
