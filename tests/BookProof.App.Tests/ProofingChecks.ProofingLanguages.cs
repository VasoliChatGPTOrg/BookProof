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

    [ AvaloniaFact( DisplayName = "The proofing rule and language editors read language tags from the same revision draft" ) ]
    public void ProofingEditorsReadDraftLanguages()
    {
        const string source = "<html xmlns='http://www.w3.org/1999/xhtml' lang='en'><head><title>Languages</title></head><body><p>Text</p></body></html>";
        var studio = OpenRevisionSource( source );
        try
        {
            var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
            var draft = source.Replace( "lang='en'", "lang='ga'", StringComparison.Ordinal );
            studio.Session.UpdateDraft( buffer, draft );
            var ( rules, closingRules ) = OpenViewDialog<ProofingRulesDialog>( studio, "proof-rules" );
            Assert.Contains( Find<ComboBox>( rules, "ProofingRuleLanguage" ).Items.OfType<DialogOption<string?>>(), option => option.Value == "ga" );
            InvokeTextDialogButton( rules, ControlsText.Cancel, closingRules );

            var ( languages, closingLanguages ) = OpenViewDialog<ProofingLanguagesDialog>( studio, "manage-languages" );
            Assert.Contains( languages.GetVisualDescendants().OfType<CheckBox>(), check => Equals( check.Tag, "ga" ) );
            InvokeTextDialogButton( languages, ControlsText.Cancel, closingLanguages );
            Assert.Equal( draft, buffer.Draft );
            Assert.Equal( source, studio.Session.Project.After!.GetDocumentSource( buffer.Path ) );
        }
        finally
        {
            studio.CloseTestSession();
        }
    }
}
