namespace Vipl.BookProof.App.Tests;

internal sealed partial class GuiSuite
{
    private void ValidationStatePresentation()
    {
        Test( "EPUB rulesets preserve custom restrictions and persists in the saved project",
            () =>
        {
            var studio = OpenRevision( Sample( "revision.epub" ) );
            studio.Session.ChangeValidationProfile( studio.Session.Project.Profile with
            {
                AllowedClasses = ValidationProfile.Set( [ "custom-class" ] )
            } );
            foreach ( var ( command, ruleset ) in new[]
            {
                ( "validation-epub3", EpubRuleset.Epub3 ), ( "validation-epub2", EpubRuleset.Epub2 )
            } )
            {
                Execute( studio, command );
                var profile = studio.Session.Project.Profile;
                Check( profile.Ruleset == ruleset && profile.AllowedClasses.SetEquals( [ "custom-class" ] ) );
                var path = Path.Combine( TempDirectory, $"{command}.bookproof" );
                Pump( studio.SaveProjectToAsync( path ) );
                var saved = Completed( ReviewProject.LoadAsync( path ) );
                Check( saved.Profile.Ruleset == ruleset && saved.Profile.AllowedClasses.SetEquals( [ "custom-class" ] ) );
            }
        } );

        // Commit a869759f introduced the scope and phase presentation contract. Issues #602 and #470 require committed
        // severity totals to come from the published findings even when the validation state has no rows of its own.
        Test( "Validation presentation distinguishes every phase while retaining committed counts scope and pending draft details",
            () =>
        {
            ValidationCheck check = new( version: 8 );
            FindingCounts counts = new( 1, 1, 0 );
            var current = ValidationStatusText.Describe( new( check, true, false, false, 0, 0 ), counts );
            Check( current.Detail == "Committed revision · project version 8 · 1 errors · 1 warnings · BookProof internal checks · EPUBCheck not run" );
            Check( current.Summary == "1 errors · 1 warnings" && current.Global == current.Summary && !current.Stale );
            var drafts = ValidationStatusText.Describe( new( check, true, true, true, 2, 1 ), counts );
            Check( drafts.Detail.Contains( "Drafts not validated (2 pending, 1 invalid)" ) && !drafts.Detail.Contains( "Stale results" ) && drafts is { Global: "Drafts unvalidated", Stale: true } );
            Check( drafts.Summary == "Drafts not validated · last committed check: 1 errors · 1 warnings" && drafts.Help.Contains( "Pending drafts are retained" ) );
            var stale = ValidationStatusText.Describe( new( check, true, true, false, 0, 0 ), counts );
            Check( stale.Detail.Contains( "Stale results; run Validation" ) && stale is { Summary: "Stale results · run Validation", Global: "Validation stale" } );
            var pending = ValidationStatusText.Describe( new( new(), true, false, false, 1, 1 ), default );
            Check( pending is { Global: "Validation pending", Stale: true } && !pending.Detail.Contains( "errors" ) );
            var failure = ValidationStatusText.Describe( new( new( failure: "Inspector failed" ), true, false, false, 1, 1 ), default );
            Check( failure.Global == "Validation failed" && failure.Detail.Contains( "Inspector failed" ) && !failure.Detail.Contains( "0 errors" ) );
            var empty = ValidationStatusText.Describe( new( new(), false, true, true, 0, 0 ), default );
            Check( empty is { Detail: "No revision validated.", Global: "Validation: no revision", Stale: false } );
        } );

        Test( "Same-instance committed edits invalidate validation labels navigation and report currency while preserving pending drafts and original bytes",
            () =>
        {
            var analysis = new ReviewAnalysis( project => [ new InspectionRow( "Issues", "Located warning", "Checked source", "book.xhtml", "Warning" )
            {
                Source = new( BookSide.Revision, "book.xhtml", project.After!.GetDocumentSource( "book.xhtml" ) )
            } ] );
            var studio = Track( new StudioWindow( ScriptedRuntime( analysis ), "compare" ) );
            studio.Show();
            var original = Sample( "original.html" );
            var originalBytes = Snapshot( original );
            Pump( studio.LoadBookAsync( BookSide.Original, original ) );
            Pump( studio.LoadBookAsync( BookSide.Revision, Sample( "revision.epub" ) ) );
            var finding = analysis.Validation.Issues.Single();
            var scope = Find<TextBlock>( studio, "StudioValidationScope" );
            var book = studio.Session.Project.After!;
            var document = book.Documents.Single();
            document.Dom.Body!.QuerySelector( "p" )!.TextContent += " committed edit";
            Check( document.Dirty );
            studio.Session.Touch();
            Check( scope.Text!.Contains( "Stale results" ) && Find<TextBlock>( studio, "StudioValidationStatusText" ).Text == "Validation stale" );
            var report = studio.CreateValidationReport();
            Check( report.AtExport is { ContentChanged: true, CommittedResultsStale: true, ProfileChanged: false } );
            Pump( studio.NavigateProblemAsync( finding ) );
            Check( studio.GlobalStatus.Text == UiText.ValidationProblemIsStaleRunValidationAndSelectThe );

            var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
            studio.Session.UpdateDraft( buffer, "<html" );
            Check( Find<TextBlock>( studio, "StudioValidationStatusText" ).Text == "Drafts unvalidated" );
            report = studio.CreateValidationReport();
            Check( report.AtExport.ContentChanged && report.AtExport.UnvalidatedDrafts.Single().HasSyntaxError && buffer.Draft == "<html" );
            Check( Preserved( original, originalBytes ) );
            studio.CloseTestSession();
        } );
    }
}
