using BookProof.App.Dialogs.References;

internal sealed partial class GuiSuite
{
    private void ImportReferencesChecks()
    {
        Test( "Bibliographic import previews project and local changes and preserves a pending XHTML draft",
            () =>
        {
            var studio = OpenRevision( LinkBook() );
            const string command = "import-references";
            var path = Path.Combine( temp, "sources.bib" );
            var local = Path.Combine( temp, "references.json" );
            var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
            const string malformed = "<html><p>";
            studio.Session.UpdateDraft( buffer, malformed );
            var history = studio.Session.HistoryCount;
            var version = studio.Session.ChangeVersion;
            studio.Files.Pick = ( title, patterns ) =>
            {
                Check( title == UiText.ImportBibliographicLibrary && patterns.SequenceEqual( [ "*.bib", "*.ris", "*.json" ] ) );
                return Task.FromResult<string?>( File.Exists( path ) ? path : null );
            };
            Check( studio.SearchCommandsFor( UiText.ImportBibliographicLibrary ).Any( match => match.Id == command && match.DisabledReason is null ) );
            Execute( studio, command );
            Check( studio.Session.ChangeVersion == version && !File.Exists( local ) );
            File.WriteAllText( path, """
                @book{citanka, title={Čitanka}, author={Žić, Ana}, year=2024}
                @book{citanka, title={Čitanka}, author={Žić, Ana}, year=2024}
                """ );

            var ( first, canceled ) = OpenTextDialog<ReferenceImportDialog>( studio, command );
            Check( !ImportButton( first ).IsEnabled );
            SelectScope( first, UiText.ReferenceImportProject );
            Check( HasSummary( first, 1, 1 ) && ImportButton( first ).IsEnabled );
            if ( Environment.GetEnvironmentVariable( "BOOKPROOF_CAPTURE_DIR" ) is { Length: > 0 } captures )
            {
                Directory.CreateDirectory( captures );
                Dispatcher.UIThread.RunJobs();
                using var frame = first.CaptureRenderedFrame();
                frame?.Save( Path.Combine( captures, "reference-import-preview.png" ), Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default );
            }
            InvokeTextDialogButton( first, UiText.Cancel, canceled );
            Check( studio.Session.ChangeVersion == version && studio.Session.HistoryCount == history && !File.Exists( local ) );

            var ( project, importing ) = OpenTextDialog<ReferenceImportDialog>( studio, command );
            SelectScope( project, UiText.ReferenceImportProject );
            InvokeTextDialogButton( project, UiText.RibbonImport, importing );
            Check( studio.Session.Project.Citations.Items.Single().Metadata.Title == "Čitanka" && studio.Session.HistoryCount == history + 1 );
            Check( buffer.Draft == malformed && buffer.Error is not null && !File.Exists( local ) );

            var ( saving, storing ) = OpenTextDialog<ReferenceImportDialog>( studio, command );
            SelectScope( saving, UiText.ReferenceImportProject );
            Check( HasSummary( saving, 0, 2 ) && !ImportButton( saving ).IsEnabled );
            SelectScope( saving, UiText.ReferenceImportLocal );
            Check( HasSummary( saving, 1, 1 ) && ImportButton( saving ).IsEnabled );
            InvokeTextDialogButton( saving, UiText.RibbonImport, storing );
            Check( File.Exists( local ) && studio.Session.HistoryCount == history + 1 );

            var ( repeated, unchanged ) = OpenTextDialog<ReferenceImportDialog>( studio, command );
            SelectScope( repeated, UiText.ReferenceImportLocal );
            Check( HasSummary( repeated, 0, 2 ) && !ImportButton( repeated ).IsEnabled );
            InvokeTextDialogButton( repeated, UiText.Cancel, unchanged );
            Check( buffer.Draft == malformed && studio.Session.Project.Citations.Items.Length == 1 );
            studio.CloseTestSession();
        } );
    }

    private static Button ImportButton( ReferenceImportDialog dialog ) => dialog.GetVisualDescendants().OfType<Button>()
        .Single( button => Equals( button.Content, UiText.RibbonImport ) );

    private static void SelectScope( ReferenceImportDialog dialog, string label )
    {
        var scope = Find<ComboBox>( dialog, "ReferenceImportDestination" );
        scope.SelectedItem = scope.Items.Cast<object>().Single( item => item.ToString() == label );
    }

    private static bool HasSummary( ReferenceImportDialog dialog, int added, int duplicates ) => dialog.GetVisualDescendants().OfType<TextBlock>()
        .Any( block => block.Text == UiText.Format( UiText.ReferenceImportSummary, 2, added, duplicates, 0, 0 ) );
}
