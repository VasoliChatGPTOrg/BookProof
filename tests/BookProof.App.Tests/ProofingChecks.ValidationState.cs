

namespace Vipl.BookProof.App.Tests;

public sealed partial class ProofingChecks
{
    [ AvaloniaFact( DisplayName = "EPUB rulesets preserve custom restrictions and persists in the saved project" ) ]
    public void EpubRulesetsPreserveCustomRestrictions()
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
            Assert.True( profile.Ruleset == ruleset && profile.AllowedClasses.SetEquals( [ "custom-class" ] ) );
            var path = Path.Combine( TempDirectory, $"{command}.bookproof" );
            Pump( studio.SaveProjectToAsync( path ) );
            var saved = Completed( ReviewProject.LoadAsync( path ) );
            Assert.True( saved.Profile.Ruleset == ruleset && saved.Profile.AllowedClasses.SetEquals( [ "custom-class" ] ) );
        }
    }

    [ AvaloniaFact( DisplayName = "Same-instance committed edits invalidate validation labels navigation and report currency while preserving pending drafts and original bytes" ) ]
    public void CommittedEditsMarkValidationStale()
    {
        var analysis = new ReviewAnalysis( project => [ new InspectionRow( "Issues", "Located warning", "Checked source", "book.xhtml", "Warning" )
        {
            Source = new( BookSide.Revision, "book.xhtml", project.After!.GetDocumentSource( "book.xhtml" ) )
        } ] );
        var studio = Track( new StudioWindow( ScriptedRuntime( analysis ), "compare" ) );
        studio.Show();
        var ( original, originalBytes ) = LoadSamples( studio );
        var finding = analysis.Validation.Issues.Single();
        var scope = Find<TextBlock>( studio, "StudioValidationScope" );
        var book = studio.Session.Project.After!;
        var document = book.Documents.Single();
        document.Dom.Body!.QuerySelector( "p" )!.TextContent += " committed edit";
        Assert.True( document.Dirty );
        studio.Session.Touch();
        Assert.True( scope.Text!.Contains( "Stale results" ) && Find<TextBlock>( studio, "StudioValidationStatusText" ).Text == "Validation stale" );
        var report = studio.CreateValidationReport();
        Assert.True( report.AtExport is { ContentChanged: true, CommittedResultsStale: true, ProfileChanged: false } );
        Pump( studio.NavigateProblemAsync( finding ) );
        Assert.True( studio.GlobalStatus.Text == FindingsText.ValidationProblemIsStaleRunValidationAndSelectThe );

        var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
        studio.Session.UpdateDraft( buffer, "<html" );
        Assert.Equal( "Drafts unvalidated", Find<TextBlock>( studio, "StudioValidationStatusText" ).Text );
        report = studio.CreateValidationReport();
        Assert.True( report.AtExport.ContentChanged && report.AtExport.UnvalidatedDrafts.Single().HasSyntaxError && buffer.Draft == "<html" );
        Assert.True( Preserved( original, originalBytes ) );
    }
}
