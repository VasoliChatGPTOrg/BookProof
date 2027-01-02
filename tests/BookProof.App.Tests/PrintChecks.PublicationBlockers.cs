namespace Vipl.BookProof.App.Tests;

public sealed partial class PrintChecks
{
    // #759: "Navigate to a broken reference, fix it and return to the same export settings. Recheck, export and open the result. Keep
    // the working book active." The whole way runs inside the Publishing workspace, through the commands that were there.
    [ AvaloniaFact( DisplayName = "A blocked publication leads to the broken reference and exports with the same choices once it is corrected" ) ]
    [ Trait( "Category", "WindowsAcceptance" ) ]
    public void PublicationResumesAfterABlocker()
    {
        const string head = "<html xmlns='http://www.w3.org/1999/xhtml' lang='en'><head><title>Blocked</title></head><body>";
        const string first = head + "<h1>One</h1><p>See the <a href='gone.xhtml'>lost chapter</a>.</p></body></html>";
        const string second = head + "<h1 id='target-heading'>Two</h1><p>Kept as it is.</p></body></html>";
        var studio = OpenTwoChapterRevision( first, second );
        ResizeStudio( studio, 1440 );
        Execute( studio, "validation", "workspace-publishing" );
        Pump( studio.WhenIdleAsync() );
        var checks = Find<ListBox>( studio, "StudioPublicationChecks" );
        var profile = studio.Session.Project.Profile;
        // The blocking check is chosen, although the missing author stands above it.
        CheckValidation( PublicationFinding.ValidationBlocksExport, canExport: false );
        Assert.Equal( PublicationFinding.Missing, studio.ShownPublicationReadiness![ PublicationCheckKind.Creator ].Finding );
        SaveCapture( studio, "win19-759-blocked-publication.png" );

        Press( "StudioPublicationSettle" );
        var problems = Find<ListBox>( studio, "StudioProblems" );
        problems.SelectedItem = Assert.Single( problems.Items );
        Press( "StudioProblemOpenSource" );
        Assert.Equal( ( "book.xhtml", "<a href='gone.xhtml'>" ), ( studio.State.ActivePath, studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ].SelectedText ) );

        // The correction is a draft; applying it checks the book again, and the same row says that nothing is left.
        var corrected = first.Replace( "gone.xhtml", "second.xhtml", StringComparison.Ordinal );
        studio.Session.UpdateDraft( studio.Session.Open( BookSide.Revision, "book.xhtml" ), corrected );
        Pump( studio.WhenIdleAsync() );
        CheckValidation( PublicationFinding.ValidationAwaitsDrafts, canExport: true );
        Press( "StudioPublicationSettle" );
        CheckValidation( PublicationFinding.ValidationCurrent, canExport: true );
        Assert.True( studio.State.ActiveWorkspace == WorkspaceKind.Publishing && ReferenceEquals( profile, studio.Session.Project.Profile ) );

        var working = studio.Session.Project.After;
        var path = Path.Combine( TempDirectory, "publication-resumed.epub" );
        var result = OpenRevision( ExportFromPublicationPanel( studio, path ) );
        CheckTwoChapterSources( result, corrected, second );
        Assert.Equal( PublicationFinding.Present, result.ReadPublicationReadiness()[ PublicationCheckKind.Title ].Finding );
        result.CloseTestSession();
        Assert.Same( working, studio.Session.Project.After );
        CheckTwoChapterSources( studio, corrected, second );
        Assert.Equal( "book.xhtml", studio.State.ActivePath );
        studio.CloseTestSession();
        return;

        void Press( string name )
        {
            Find<Button>( studio, name ).RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
            Pump( studio.WhenIdleAsync() );
        }

        void CheckValidation( PublicationFinding finding, bool canExport )
        {
            var chosen = Assert.IsType<ViewChoice<PublicationCheck>>( checks.SelectedItem ).Value;
            Assert.Equal( ( PublicationCheckKind.Validation, finding ), ( chosen.Kind, chosen.Finding ) );
            Assert.Equal( canExport, Find<Button>( studio, "StudioPublicationExport" ).IsEnabled );
        }
    }
}
