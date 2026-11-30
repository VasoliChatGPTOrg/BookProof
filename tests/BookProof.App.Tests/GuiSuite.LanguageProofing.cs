using BookProof.App.Dialogs.Proofing;

internal sealed partial class GuiSuite
{
    private void GrammarProofingChecks()
    {
        Test( "Local grammar checks mixed-language text and reveals an exact source range without applying corrections", () =>
        {
            const string source = "<html xmlns='http://www.w3.org/1999/xhtml' lang='en'><head><title>Proof</title></head><body><p>They <em>is</em> here.</p><p lang='fr'>They is here.</p><pre>They is here.</pre></body></html>";
            var studio = OpenRevisionSource( source );
            var ( dialog, command ) = OpenTextDialog<ProofingResultsDialog>( studio, "proof-grammar" );
            var finding = dialog.GetVisualDescendants().OfType<ListBox>().Single().Items.OfType<ViewChoice<ProofingDiagnostic>>().Single().Value;
            Check( finding.Category == ProofingDiagnosticKind.Grammar && finding.Language == "en" && finding.Suggestion?.After == "are" );
            Check( finding.Range.Offset == source.IndexOf( "is</em>", StringComparison.Ordinal ) && finding.Range.Length == 2 );
            var unsupported = UiText.Format( UiText.GrammarProofingUnavailable, "fr" );
            Check( dialog.GetVisualDescendants().OfType<TextBlock>().Any( block => block.Text?.Contains( unsupported, StringComparison.Ordinal ) == true ) );
            InvokeTextDialogButton( dialog, UiText.Cancel, command );
            Execute( studio, "proof-filter-grammar" );
            Execute( studio, "proof-issue-next" );
            var code = studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ];
            Check( code.SelectedText == "is" && code.Text == source );
            studio.CloseTestSession();
        } );
    }
}
