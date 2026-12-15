using Vipl.BookProof.Proofing.Localization;

namespace Vipl.BookProof.App.Tests;

internal sealed partial class GuiSuite
{
    private void CheckProofingLanguages()
    {
        const string source = "<html xmlns='http://www.w3.org/1999/xhtml' lang='en'><head><title>Languages</title></head><body>"
            + "<p>pаssage</p><p lang='fr'>pаssage</p></body></html>";
        var studio = OpenRevisionWithProofingTerm( source, "sr-Latn", "čita" );
        Check( ReadProofingCandidates( studio ).Length == 2 );
        var ( dialog, command ) = OpenViewDialog<ProofingLanguagesDialog>( studio, "manage-languages" );
        var boxes = dialog.GetVisualDescendants().OfType<CheckBox>().ToDictionary( box => ( string ) box.Tag!, StringComparer.Ordinal );
        Check( boxes.ContainsKey( "en-GB" ) && boxes.ContainsKey( "en-US" ) && boxes.ContainsKey( "sr-Cyrl" ) );
        Check( Equals( boxes[ "sr-Latn" ].Content, UiText.Format( ProofingText.ProofingLanguageDictionaryCounts, "sr-Latn", 1, 0 ) ) );
        boxes[ "fr" ].IsChecked = false;
        InvokeTextDialogButton( dialog, ControlsText.Apply, command );
        Check( ReadProofingCandidates( studio, "issue-navigation" ).Single().Language == "en" );
        ReopenProject( studio, "proofing-languages.bookproof" );
        Check( studio.State.DisabledProofingLanguages.Single() == "fr" && ReadProofingCandidates( studio ).Single().Language == "en" );
        Check( studio.Session.Project.After!.GetDocumentSource( "book.xhtml" ) == source );
        studio.CloseTestSession();
    }
}
