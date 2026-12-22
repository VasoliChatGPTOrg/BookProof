using Vipl.BookProof.Proofing.Localization;

namespace Vipl.BookProof.App.Tests;

public sealed partial class ProofingChecks
{
    [ AvaloniaFact( DisplayName = "Local grammar checks mixed-language text and reveals an exact source range without applying corrections" ) ]
    public void LocalGrammarChecksMixedLanguageText()
    {
        const string source = "<html xmlns='http://www.w3.org/1999/xhtml' lang='en'><head><title>Proof</title></head><body><p>They <em>is</em> here.</p><p lang='fr'>They is here.</p><pre>They is here.</pre></body></html>";
        var studio = OpenRevisionSource( source );
        CheckLanguageFinding( studio, source, ProofingDiagnosticKind.Grammar, "en", "is", "are",
            UiText.Format( ProofingText.GrammarProofingUnavailable, "fr" ) );
    }

    // Issue #285 (installed spelling dictionaries, a7368d47): spelling follows the range language and reports a language
    // without a dictionary. Issue #464 moved its dictionary setup into WithInstalledDictionary, which the choice check shares.
    [ AvaloniaFact( DisplayName = "Installed spelling dictionaries use range language, ignore mixed scripts and project terms, and report missing dictionaries" ) ]
    public void InstalledSpellingDictionariesUseRangeLanguage()
    {
        const string source = "<html xmlns='http://www.w3.org/1999/xhtml' lang='en-GB'><head><title>Proof</title></head><body><p><em>teh</em> BookProof pаssage</p><p lang='fr'>Bonjour.</p></body></html>";
        WithInstalledDictionary( source,
            [ "the" ],
            ( studio, folder ) =>
        {
            studio.State.ProjectDictionary.Add( ProofingTerm.Create( "en-GB", "BookProof" ) );
            CheckLanguageFinding( studio, source, ProofingDiagnosticKind.Spelling, "en-GB", "teh", "the",
                UiText.Format( ProofingText.SpellingProofingUnavailable, "fr", folder ) );
        } );
    }

    // Issue #464 (a choice of several suggestions): the panel lists every suggestion of the selected finding, and Replace and
    // Replace all apply the chosen one instead of the first, keeping each occurrence's casing; one Undo restores the book.
    [ AvaloniaFact( DisplayName = "A misspelling offers its dictionary's suggestions and the proofing panel applies the one chosen, in each occurrence's casing" ) ]
    public void CheckProofingSuggestionChoice()
    {
        const string source = "<html xmlns='http://www.w3.org/1999/xhtml' lang='en'><head><title>Proof</title></head><body><p>Teh end and teh start.</p></body></html>";
        // The fixture's navigation document names the book "A small editorial test".
        WithInstalledDictionary( source,
            [ "tea", "ten", "the", "end", "and", "start", "a", "small", "editorial", "test" ],
            ( studio, _ ) =>
        {
            var findings = ReadProofingCandidates( studio, "proof-spelling" );
            Assert.True( findings.Length == 2 && findings[ 0 ].Replacements.SequenceEqual( [ "Tea", "Ten", "The" ] ) && findings[ 1 ].Replacements.SequenceEqual( [ "tea", "ten", "the" ] ),
                "The misspellings did not offer their suggestions: " + string.Join( "; ", findings.Select( finding => finding.MatchText + ": " + string.Join( ", ", finding.Replacements ) ) ) );
            // Issue #464 (searchable findings): a secondary suggestion can find its row and navigate to the original word.
            Execute( studio, "panel-issues" );
            var search = Find<TextBox>( studio, "StudioProofingIssueSearch" );
            search.Text = "not offered";
            var listed = Find<ListBox>( studio, "StudioProofingIssues" );
            Assert.True( listed.ItemCount == 0, "An unmatched search did not hide the spelling findings" );
            search.Text = " tEn ";
            Assert.True( listed.ItemCount == 2, "Searching a secondary suggestion did not find both spellings with their casing" );
            Execute( studio, "proof-issue-next" );
            Assert.True( listed.SelectedIndex == 0 && !studio.Session.HasDrafts, "Filtered navigation did not select the first finding without editing" );
            search.Text = "";
            var suggestions = Find<ListBox>( studio, "StudioProofingSuggestions" );
            Assert.True( suggestions is { IsVisible: true, ItemCount: 3, SelectedIndex: 0 }, "The panel did not list the selected finding's suggestions" );
            suggestions.SelectedIndex = 1;
            Assert.True( ( Find<TextBlock>( studio, "StudioProofingIssueDetail" ).Text ?? "" ).EndsWith( "Ten", StringComparison.Ordinal ), "The detail did not name the chosen suggestion" );
            var ( confirmation, apply ) = OpenViewDialog<ConfirmationDialog>( studio, "replace-proof-issue" );
            InvokeTextDialogButton( confirmation, ControlsText.Apply, apply );
            ExpectBook( source.Replace( "Teh end", "Ten end", StringComparison.Ordinal ), "Replace did not apply the chosen suggestion" );
            Execute( studio, "undo" );

            ReadProofingCandidates( studio, "proof-spelling" );
            Execute( studio, "proof-issue-next" );
            suggestions.SelectedIndex = 2;
            var ( selection, applying ) = OpenViewDialog<ProofingReplacementSelectionDialog>( studio, "replace-all-proof" );
            Assert.True( Find<ListBox>( selection, "ProofingReplacementChoices" ).ItemCount == 2, "Replace all did not offer both occurrences of the word" );
            InvokeTextDialogButton( selection, ControlsText.Apply, applying );
            ExpectBook( source.Replace( "Teh end and teh", "The end and the", StringComparison.Ordinal ), "Replace all did not apply the chosen suggestion in each occurrence's casing" );
            Execute( studio, "undo" );
            ExpectBook( source, "Undo did not restore the book" );
            Assert.False( suggestions.IsVisible, "A stale finding still offered suggestions" );
            return;

            void ExpectBook( string expected, string message ) => Assert.True( studio.Session.Project.After!.GetDocumentSource( "book.xhtml" ) == expected, message );
        } );
    }

    /// <summary>Opens the source with an installed English dictionary of the given words, which it removes afterwards.</summary>
    private void WithInstalledDictionary( string source, string[] words, Action<StudioWindow, string> check )
    {
        var studio = OpenRevisionSource( source );
        var folder = Path.Combine( Path.GetDirectoryName( studio.Appearance.SettingsPath )!, InstalledSpellingDictionaries.DirectoryName );
        Directory.CreateDirectory( folder );
        var dictionary = Path.Combine( folder, "language-test.bookproofdict" );
        try
        {
            Pump( ProofingDictionaryFile.WriteAsync( dictionary, "en", [ .. words.Select( word => ProofingTerm.Create( "en", word ) ) ], [] ) );
            check( studio, folder );
        }
        finally
        {
            File.Delete( dictionary );
            studio.CloseTestSession();
        }
    }

    private static void CheckLanguageFinding( StudioWindow studio, string source, ProofingDiagnosticKind kind, string language, string original, string replacement,
        string unsupported )
    {
        var commandName = kind == ProofingDiagnosticKind.Grammar ? "grammar" : "spelling";
        var marker = original + "</em>";
        PlaceCodeCaret( studio, BookSide.Revision, "book.xhtml", marker, 0 );
        studio.State.Proofing = studio.State.Proofing with
        {
            DefaultScope = ProofingScopeKind.Section
        };
        var ( dialog, command ) = OpenViewDialog<ProofingResultsDialog>( studio, "proof-" + commandName );
        var findings = ReadProofingCandidates( dialog );
        Assert.True( findings.Length == 1,
            string.Join( Environment.NewLine, findings.Select( item => $"{item.Path} [{item.Language}]: {item.MatchText}" ) ) );
        var finding = findings[ 0 ];
        Assert.True( finding.Category == kind && finding.Language == language );
        Assert.True( finding.Suggestion?.After == replacement && finding.Range.Length == original.Length );
        Assert.True( finding.Range.Offset == source.IndexOf( marker, StringComparison.Ordinal ) );
        Assert.Contains( dialog.GetVisualDescendants().OfType<TextBlock>(), block => block.Text?.Contains( unsupported, StringComparison.Ordinal ) == true );
        InvokeTextDialogButton( dialog, ControlsText.Cancel, command );
        Execute( studio, "view-design", "proof-filter-" + commandName, "proof-issue-next" );
        var design = studio.State.ViewFor( BookSide.Revision, "book.xhtml" ).Selection;
        Assert.True( studio.State.Editor == EditorView.Design && design?.Anchor.SourceOffset == finding.Range.Offset );
        Assert.True( design?.Active.TextOffset - design?.Anchor.TextOffset == original.Length );

        Execute( studio, "view-code", "proof-issue-reveal" );
        var code = studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ];
        Assert.True( code.SelectedText == original && code.Text == source );
        var ( confirmation, apply ) = OpenViewDialog<ConfirmationDialog>( studio, "replace-proof-issue" );
        InvokeTextDialogButton( confirmation, ControlsText.Apply, apply );
        var corrected = source.Remove( finding.Range.Offset, finding.Range.Length ).Insert( finding.Range.Offset, replacement );
        Assert.True( studio.Session.Project.After!.GetDocumentSource( "book.xhtml" ) == corrected );
        Execute( studio, "undo" );
        Assert.True( studio.Session.Project.After!.GetDocumentSource( "book.xhtml" ) == source );
    }
}
