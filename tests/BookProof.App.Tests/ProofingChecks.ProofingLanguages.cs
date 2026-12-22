using Vipl.BookProof.Proofing.Localization;

namespace Vipl.BookProof.App.Tests;

public sealed partial class ProofingChecks
{
    [ AvaloniaFact( DisplayName = "Proofing language variants list dictionary entries and persist exclusions without rewriting the book" ) ]
    public void CheckProofingLanguages()
    {
        const string source = "<html xmlns='http://www.w3.org/1999/xhtml' lang='en'><head><title>Languages</title></head><body>"
            + "<p>pаssage</p><p lang='fr'>pаssage</p></body></html>";
        var studio = OpenRevisionWithProofingTerm( source, "sr-Latn", "čita" );
        Assert.Equal( 2, ReadProofingCandidates( studio ).Length );
        var ( dialog, command ) = OpenViewDialog<ProofingLanguagesDialog>( studio, "manage-languages" );
        var boxes = dialog.GetVisualDescendants().OfType<CheckBox>().ToDictionary( box => ( string ) box.Tag!, StringComparer.Ordinal );
        Assert.True( boxes.ContainsKey( "en-GB" ) && boxes.ContainsKey( "en-US" ) && boxes.ContainsKey( "sr-Cyrl" ) );
        Assert.True( Equals( boxes[ "sr-Latn" ].Content, UiText.Format( ProofingText.ProofingLanguageDictionaryCounts, "sr-Latn", 1, 0 ) ) );
        boxes[ "fr" ].IsChecked = false;
        InvokeTextDialogButton( dialog, ControlsText.Apply, command );
        Assert.Equal( "en", ReadProofingCandidates( studio, "issue-navigation" ).Single().Language );
        ReopenProject( studio, "proofing-languages.bookproof" );
        Assert.True( studio.State.DisabledProofingLanguages.Single() == "fr" && ReadProofingCandidates( studio ).Single().Language == "en" );
        Assert.True( studio.Session.Project.After!.GetDocumentSource( "book.xhtml" ) == source );
    }
}
