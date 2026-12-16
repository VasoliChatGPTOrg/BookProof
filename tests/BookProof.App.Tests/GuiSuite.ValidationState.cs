using Vipl.BookProof.ReviewEngine;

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
            Check( studio.GlobalStatus.Text == FindingsText.ValidationProblemIsStaleRunValidationAndSelectThe );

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
