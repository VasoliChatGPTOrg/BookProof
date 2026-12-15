using System.Globalization;
using Vipl.BookProof.Core;

namespace Vipl.BookProof.Findings.Tests;

internal sealed partial class FindingsSuite
{
    // Commit a869759f introduced the scope and phase presentation contract. Issues #602 and #470 require committed
    // severity totals to come from the published findings even when the validation state has no rows of its own.
    // Moved here from the integrated GUI suite with the status text (#649): the presentation needs no window. The
    // expected texts are the neutral English catalog, so the check states its interface language.
    private static Task ValidationPresentation() => UnderCulture( CultureInfo.InvariantCulture,
        () =>
    {
        ValidationCheck check = new( version: 8 );
        FindingCounts counts = new( 1, 1, 0 );
        var current = ValidationStatusText.Describe( new( check, true, false, false, 0, 0 ), counts );
        Check( current.Detail == "Committed revision · project version 8 · 1 errors · 1 warnings · BookProof internal checks · EPUBCheck not run" );
        Check( current.Summary == "1 errors · 1 warnings" && current.Global == current.Summary && !current.Stale );

        var drafts = ValidationStatusText.Describe( new( check, true, true, true, 2, 1 ), counts );
        Check( drafts.Detail.Contains( "Drafts not validated (2 pending, 1 invalid)" ) && !drafts.Detail.Contains( "Stale results" ) &&
               drafts is { Global: "Drafts unvalidated", Stale: true } );
        Check( drafts.Summary == "Drafts not validated · last committed check: 1 errors · 1 warnings" && drafts.Help.Contains( "Pending drafts are retained" ) );

        var stale = ValidationStatusText.Describe( new( check, true, true, false, 0, 0 ), counts );
        Check( stale.Detail.Contains( "Stale results; run Validation" ) && stale is { Summary: "Stale results · run Validation", Global: "Validation stale" } );

        var pending = ValidationStatusText.Describe( new( new(), true, false, false, 1, 1 ), default );
        Check( pending is { Global: "Validation pending", Stale: true } && !pending.Detail.Contains( "errors" ) );

        var failure = ValidationStatusText.Describe( new( new( failure: "Inspector failed" ), true, false, false, 1, 1 ), default );
        Check( failure.Global == "Validation failed" && failure.Detail.Contains( "Inspector failed" ) && !failure.Detail.Contains( "0 errors" ) );

        var empty = ValidationStatusText.Describe( new( new(), false, true, true, 0, 0 ), default );
        Check( empty is { Detail: "No revision validated.", Global: "Validation: no revision", Stale: false } );
        return Task.FromResult( true );
    } );
}
