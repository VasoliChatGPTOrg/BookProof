using BookProof.App.Dialogs.Proofing;

internal sealed partial class GuiSuite
{
    private void LanguageProofingChecks()
    {
        Test( "Local grammar checks mixed-language text and reveals an exact source range without applying corrections",
            () =>
        {
            const string source = "<html xmlns='http://www.w3.org/1999/xhtml' lang='en'><head><title>Proof</title></head><body><p>They <em>is</em> here.</p><p lang='fr'>They is here.</p><pre>They is here.</pre></body></html>";
            var studio = OpenRevisionSource( source );
            CheckLanguageFinding( studio, source, ProofingDiagnosticKind.Grammar, "en", "is", "are",
                UiText.Format( UiText.GrammarProofingUnavailable, "fr" ) );
            studio.CloseTestSession();
        } );

        Test( "Installed spelling dictionaries use range language, ignore mixed scripts and project terms, and report missing dictionaries",
            () =>
        {
            const string source = "<html xmlns='http://www.w3.org/1999/xhtml' lang='en-GB'><head><title>Proof</title></head><body><p><em>teh</em> BookProof pаssage</p><p lang='fr'>Bonjour.</p></body></html>";
            var studio = OpenRevisionSource( source );
            var folder = Path.Combine( Path.GetDirectoryName( studio.Appearance.SettingsPath )!, InstalledSpellingDictionaries.DirectoryName );
            Directory.CreateDirectory( folder );
            var dictionary = Path.Combine( folder, "language-test.bookproofdict" );
            try
            {
                Pump( ProofingDictionaryFile.WriteAsync( dictionary, "en", [ ProofingTerm.Create( "en", "the" ) ], [] ) );
                studio.State.ProjectDictionary.Add( ProofingTerm.Create( "en-GB", "BookProof" ) );
                CheckLanguageFinding( studio, source, ProofingDiagnosticKind.Spelling, "en-GB", "teh", "the",
                    UiText.Format( UiText.SpellingProofingUnavailable, "fr", folder ) );
            }
            finally
            {
                File.Delete( dictionary );
                studio.CloseTestSession();
            }
        } );
    }

    private void CheckLanguageFinding( StudioWindow studio, string source, ProofingDiagnosticKind kind, string language, string original, string replacement,
        string unsupported )
    {
        var commandName = kind == ProofingDiagnosticKind.Grammar ? "grammar" : "spelling";
        var ( dialog, command ) = OpenTextDialog<ProofingResultsDialog>( studio, "proof-" + commandName );
        var finding = dialog.GetVisualDescendants().OfType<ListBox>().Single().Items.OfType<ViewChoice<ProofingDiagnostic>>().Single().Value;
        Check( finding.Category == kind && finding.Language == language );
        Check( finding.Suggestion?.After == replacement && finding.Range.Length == original.Length );
        Check( finding.Range.Offset == source.IndexOf( original + "</em>", StringComparison.Ordinal ) );
        Check( dialog.GetVisualDescendants().OfType<TextBlock>().Any( block => block.Text?.Contains( unsupported, StringComparison.Ordinal ) == true ) );
        InvokeTextDialogButton( dialog, UiText.Cancel, command );
        Execute( studio, "proof-filter-" + commandName, "proof-issue-next" );
        var code = studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ];
        Check( code.SelectedText == original && code.Text == source );
    }
}
