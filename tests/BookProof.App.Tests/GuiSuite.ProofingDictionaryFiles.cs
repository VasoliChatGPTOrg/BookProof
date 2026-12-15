using System.Text;
using Vipl.BookProof.Proofing.Localization;

namespace Vipl.BookProof.App.Tests;

internal sealed partial class GuiSuite
{
    private void CheckImportProofingDictionary()
    {
        var studio = OpenRevision( LinkBook() );
        const string valid = """{"version":1,"language":"sr-Latn","terms":["čita","čita","knjiga"]}""";
        var path = Path.Combine( TempDirectory, "serbian.bookproofdict" );
        var encoding = Encoding.Unicode;
        studio.Files.Pick = ( _, patterns ) => Task.FromResult( patterns.Contains( "*.bookproofdict" ) ? path : null );
        studio.State.ProjectDictionary.Add( ProofingTerm.Create( "sr-Latn", "knjiga" ) );
        File.WriteAllText( path, """{"version":1,"language":"sr-Latn","terms":["new",42]}""", encoding );
        Execute( studio, "import-dictionary" );
        Check( studio.State.ProjectDictionary.Count == 1 && !ViewWindows<ProofingDictionaryImportDialog>( studio ).Any() );
        File.WriteAllText( path, valid, encoding );
        foreach ( var answer in new[] { ControlsText.Cancel, ControlsText.RibbonImport } )
        {
            var ( dialog, importing ) = OpenViewDialog<ProofingDictionaryImportDialog>( studio, "import-dictionary" );
            var preview = dialog.GetVisualDescendants().OfType<TextBlock>().Select( block => block.Text ).ToArray();
            Check( preview.Contains( UiText.Format( ProofingText.ProofingDictionaryImportSummary, "sr-Latn", "UTF-16", 3 ) ) );
            Check( preview.Contains( UiText.Format( ProofingText.ProofingDictionaryImportDuplicates, 1, 1, 1 ) ) );
            InvokeTextDialogButton( dialog, answer, importing );
            Check( studio.State.ProjectDictionary.Count == ( answer == ControlsText.Cancel ? 1 : 2 ) );
        }
        Check( studio.State.ProjectDictionary.Any( term => term.Text == "čita" ) && studio.Session.HistoryCount == 0 );
        studio.CloseTestSession();
    }

    private void CheckExportProofingDictionary()
    {
        const string source = "<html xmlns='http://www.w3.org/1999/xhtml' lang='sr-Latn'><head><title>Words</title></head><body><p>Poverljivo</p></body></html>";
        var studio = OpenRevisionSource( source );
        PickProofingTerm( studio, "Poverljivo" );
        var ( personal, add ) = OpenViewDialog<ProofingTermDialog>( studio, "add-personal-word" );
        InvokeTextDialogButton( personal, ControlsText.Apply, add );
        studio.State.ProjectDictionary.AddRange( [ ProofingTerm.Create( "sr-Latn", "čita" ), ProofingTerm.Create( "sr-Cyrl", "књига" ) ] );
        var path = Path.Combine( TempDirectory, "export.bookproofdict" );
        File.WriteAllText( path, "previous contents" );
        studio.Files.SavePath = ( _, _ ) => Task.FromResult<string?>( null );
        Choose();
        Check( File.ReadAllText( path ) == "previous contents" );

        studio.Files.SavePath = ( _, pattern ) => Task.FromResult( pattern == "*.bookproofdict" ? path : null );
        Choose();
        var exported = ProofingDictionaryFile.Parse( File.ReadAllBytes( path ) );
        Check( exported is { Language: "sr-Latn", Encoding: "UTF-8" } && exported.Terms.Single().Text == "čita" );
        CloseUnchangedSource( studio, source );
        return;

        void Choose()
        {
            var ( dialog, command ) = OpenViewDialog<ProofingDictionaryExportDialog>( studio, "export-dictionary" );
            Find<ComboBox>( dialog, "DictionaryExportLanguage" ).SelectedItem = "sr-Latn";
            InvokeTextDialogButton( dialog, ControlsText.RibbonExport, command );
        }
    }
}
