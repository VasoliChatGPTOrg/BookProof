using System.Xml.Linq;
using Vipl.BookProof.Proofing.Localization;

namespace Vipl.BookProof.App.Tests;

internal sealed partial class GuiSuite
{
    private void TextTransforms()
    {
        foreach ( var ( name, body, start, end, command, expected, skip ) in new[]
        {
            ( "Case preview converts German sharp S with backward selection and one Undo",
                "<p lang='de'><em>Stra</em>ße</p>", "Stra", "ße", "case-upper", "STRASSE", false ),
            // Issue #604 (commands no test named): Change case offers every case; its first preview, sentence case, applies.
            ( "Change case previews every case and applies the first, sentence case, in one Undo",
                "<p>mixed CASE text</p>", "mixed", "text", "change-case", "Mixed case text", false ),
            ( "Unicode normalization previews selected author text and removes no markup",
                "<p>c\u030cita</p>", "c\u030c", "ita", "cleanup-unicode", "čita", false ),
            ( "Ligature preview converts only the selected occurrence and preserves discretionary characters",
                "<p>ﬀ <em>ﬁ</em> co\u00adpy</p>", "ﬀ", "ﬁ", "expand-ligatures", "ﬀ fi co\u00adpy", true ),
            ( "Whitespace preview collapses selected Unicode spaces and retains nonbreaking spacing",
                "<p>Keep together  now</p>", "Keep", "now", "cleanup-whitespace", "Keep together now", false ),
            ( "Confusable preview changes the approved Cyrillic lookalike and leaves the rejected one",
                "<p lang='en'>pаssage tеxt</p>", "pаssage", "tеxt", "cleanup-confusables", "pаssage text", true ),
            ( "Transliteration changes the chosen Serbian range and Undo restores it verbatim",
                "<p lang='sr'>Njegoš i ljubav</p>", "Njegoš", "ljubav", "transliterate-to-cyrillic", "Његош и љубав", false ),
            ( "OCR dehyphenation can reject one proposed line join",
                "<p>exam-\nple and para-\ngraph</p>", "exam", "graph", "dehyphenate", "exam-\nple and paragraph", true )
        } )
        {
            Test( name, () => CheckTextTransform( body, start, end, command, expected, skip ) );
        }
        Test( "Mixed script suggestions navigate to the original word without editing it", NavigateMixedScript );
        Test( "Dismissing one repeated passage leaves the other finding and the draft intact", DismissRepeatedPassage );
        Test( "Opt-in autocorrect changes typed boundaries only and restores the original token in one Undo", CheckAutocorrectTyping );
        Test( "Editing and importing autocorrect lists is explicit, rejects duplicate conflicts and preserves author text", CheckAutocorrectList );
        Test( "Dictionary panels show both lexicons and retain independent docking from proofing issues", CheckProofingDictionariesPanel );
        Test( "Proofing language variants list dictionary entries and persist exclusions without rewriting the book", CheckProofingLanguages );
        Test( "Dictionary export round trips the selected language and excludes personal terms and other languages", CheckExportProofingDictionary );
        Test( "Dictionary import previews encoding and duplicates and rejects a malformed file without changes", CheckImportProofingDictionary );
        Test( "The personal dictionary deduplicates canonical Unicode and retains distinct script tags across projects", CheckAddPersonalProofingTerm );
        Test( "Adding an accepted term only updates the selected project dictionary and its findings", CheckAddProjectProofingTerm );
        Test( "Dictionary management edits project terms and keeps personal dictionary entries across projects", CheckProofingDictionaries );
        Test( "The independent proofing panel retains its finding while floating or hidden and restores its dock layout", CheckProofingIssuesPanel );
        Test( "The proofing panel filters findings by their text, navigates only the filtered findings and shows the selected finding's context, line and column",
            CheckProofingIssueSearch );
        Test( "The proofing panel lists accepted and ignored findings with their status, refuses to correct them and hides them under Unresolved",
            CheckProofingFindingStatus );
        Test( "The proofing panel marks single-book proofing and refuses corrections while the read-only original is the active pane",
            CheckProofingReadOnlyReference );
        Test( "Validation problems and proofing findings share one findings table with aligned severity category and status columns",
            CheckSharedFindingsTable );
        Test( "Live proofing debounces draft changes without moving the caret and cancels for invalid, disabled or closed sources", CheckLiveProofing );
        Test( "Batch proofing rejects a changed draft, then commits the selected cross-chapter matches together", CheckBatchProofingReplacement );
        // #464 and #646. Confirming the old list cannot authorize a different filter or edit hidden suggestions.
        Test( "A pending proofing list loses permission to replace when the visible findings change", CheckChangedProofingList );
        Test( "Accepting the listed suggestions applies only the findings the filters list, in one undoable change", CheckListedProofingReplacement );
        Test( "Replacing one confirmed proofing suggestion retains markup and the remaining queue", CheckProofingReplacement );
        Test( "Disabling a proofing rule leaves other current candidates available and persists across reopen", CheckProofingRules );
        Test( "Proofing exclusion persists across reopen without altering author language or nearby findings", CheckProofingExclusion );
        Test( "Manage ignores reveals current source and restores candidates only after confirmed removal", CheckManageProofingIgnores );
        Test( "Ignore all persists a rule and leaves the same OCR word visible in another language", CheckIgnoreMatchingProofingIssues );
        Test( "Ignore once suppresses only the selected finding and expires after its source changes", CheckIgnoreProofingOccurrence );
        Test( "Proofing navigation selects exact cross-chapter ranges and refuses stale findings", CheckProofingNavigation );
        Test( "Check runs available proofing engines and reports missing providers without applying changes", CheckProofingRun );
        Test( "Proofing settings persist the chosen scope and engine availability without editing the book", CheckProofingOptions );
        Test( "OCR proofing finds a possible split word in a second chapter without editing either chapter", InspectOcrCandidate );
        Test( "Local language detection requires acceptance and abstains on mixed or short selections", DetectSelectedLanguage );
        Test( "Language inventory opens the selected content range without editing the book", NavigateLanguageRange );
        Test( "Review ligatures respect scope and language, and undo accepted edits across files together", ReviewScopedLigatures );
        Test( "Format Source options preview safe physical line breaks and preserve the draft on Cancel and Undo", CheckConfiguredSourceFormatting );
        Test( "Source scope limits formatting to selected tags and previews whole-book cleanup with Cancel and Undo", ScopeSourceChanges );
    }

    private StudioWindow OpenFirstProofingCandidate( string source, int expectedCount )
    {
        var studio = OpenRevisionSource( source );
        Check( ReadProofingCandidates( studio ).Length == expectedCount );
        Execute( studio, "proof-issue-next" );
        return studio;
    }

    private void CheckProofingReplacement()
    {
        const string source = "<html xmlns='http://www.w3.org/1999/xhtml' lang='en'><head><title>Proofing</title></head><body>"
            + "<p><em id='term'>ﬀ</em> and ﬃ</p></body></html>";
        var studio = OpenFirstProofingCandidate( source, 2 );
        foreach ( var answer in new[] { ControlsText.Cancel, ControlsText.Apply } )
        {
            var ( dialog, command ) = OpenTextDialog<ConfirmationDialog>( studio, "replace-proof-issue" );
            InvokeTextDialogButton( dialog, answer, command );
            var expected = answer == ControlsText.Apply ? source.Replace( 'ﬀ'.ToString(), "ff", StringComparison.Ordinal ) : source;
            Check( studio.Session.Project.After!.GetDocumentSource( "book.xhtml" ) == expected );
        }
        Check( ReadProofingCandidates( studio, "issue-navigation" ).Single().Suggestion is { Before: "ﬃ", After: "ffi" } );
        UndoRestoresChapter( studio, source );
        studio.CloseTestSession();
    }

    private void CheckProofingRules()
    {
        const string source = "<html xmlns='http://www.w3.org/1999/xhtml' lang='en'><head><title>Rules</title></head><body><p>ﬀ and exam-\nple.</p></body></html>";
        var studio = OpenRevisionSource( source );
        Check( ReadProofingCandidates( studio ).Length == 2 );
        foreach ( var answer in new[] { ControlsText.Cancel, ControlsText.Apply } )
        {
            var ( dialog, command ) = OpenViewDialog<ProofingRulesDialog>( studio, "proof-rules" );
            var rule = dialog.GetVisualDescendants().OfType<CheckBox>().Single( box => Equals( box.Content, ProofingText.ProofingLigatureRule ) );
            rule.IsChecked = false;
            InvokeTextDialogButton( dialog, answer, command );
            Check( studio.State.DisabledProofingRules.Count == ( answer == ControlsText.Cancel ? 0 : 1 ) );
        }
        Check( ReadProofingCandidates( studio, "issue-navigation" ).Single().OcrArtifact == OcrArtifact.LineWrap );
        ReopenProject( studio, "proofing-rules.bookproof" );
        Check( ReadProofingCandidates( studio ).Single().OcrArtifact == OcrArtifact.LineWrap );
        CloseUnchangedSource( studio, source );
    }

    private void CheckProofingExclusion()
    {
        const string source = "<html xmlns='http://www.w3.org/1999/xhtml' lang='en'><head><title>Scope</title></head><body><p>First ﬀ, then ﬃ.</p></body></html>";
        var studio = OpenRevisionSource( source );
        Pick( 0 );
        var path = Path.Combine( TempDirectory, "proofing-exclusion.bookproof" );
        Pump( studio.SaveProjectToAsync( path ) );
        Pump( studio.LoadProjectLiveAsync( path ) );
        var result = ReadProofingCandidates( studio ).Single();
        Check( result is { MatchText: "ﬃ", Language: "en" } );
        Check( studio.State.ProofingExclusions.Single().Start == source.IndexOf( 'ﬀ', StringComparison.Ordinal ) );

        Pick( 1 );
        Check( ReadProofingCandidates( studio ).Length == 2 && studio.State.ProofingExclusions.Count == 0 );
        CloseUnchangedSource( studio, source );
        return;

        void Pick( int option )
        {
            var editor = PlaceCodeCaret( studio, BookSide.Revision, "book.xhtml", "ﬀ", 0 );
            var offset = editor.CaretOffset;
            new SourceSelection( offset, offset + 1 ).Restore( editor, true );
            var ( dialog, command ) = OpenTextDialog<TextChoiceDialog>( studio, "proof-no-language" );
            dialog.GetVisualDescendants().OfType<ComboBox>().Single().SelectedIndex = option;
            InvokeTextDialogButton( dialog, ControlsText.Apply, command );
        }
    }

    private void CheckManageProofingIgnores()
    {
        const string source = "<html xmlns='http://www.w3.org/1999/xhtml' lang='en'><head><title>Ignore</title></head><body><p>ﬀ and ﬃ</p></body></html>";
        var studio = OpenRevisionSource( source );
        var editor = PlaceCodeCaret( studio, BookSide.Revision, "book.xhtml", "ﬀ", 0 );
        studio.State.ProofingIgnoreRules.AddRange( [ new( null, "ﬀ", "en", ProofingScopeKind.Book ), new( null, "ﬃ", "en", ProofingScopeKind.Book ) ] );
        Check( ReadProofingCandidates( studio ).Length == 0 );
        var ( locations, reveal ) = OpenViewDialog<ProofingIgnoreDialog>( studio, "manage-ignore" );
        InvokeTextDialogButton( locations, ControlsText.StyleUsageGoTo, reveal );
        Check( editor.CaretOffset == source.IndexOf( 'ﬀ', StringComparison.Ordinal ) );

        Remove( ProofingText.RemoveProofingIgnore, ControlsText.Cancel );
        Check( studio.State.ProofingIgnoreRules.Count == 2 );
        Remove( ProofingText.RemoveProofingIgnore, ProofingText.RemoveProofingIgnore );
        Check( ReadProofingCandidates( studio ).Length == 1 );
        Remove( ProofingText.RemoveAllProofingIgnores, ProofingText.RemoveAllProofingIgnores );
        Check( ReadProofingCandidates( studio ).Length == 2 );
        CloseUnchangedSource( studio, source );
        return;

        void Remove( string command, string confirmation )
        {
            var ( dialog, task ) = OpenViewDialog<ProofingIgnoreDialog>( studio, "manage-ignore" );
            dialog.GetVisualDescendants().OfType<Button>().Single( button => Equals( button.Content, command ) ).RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
            WaitForUi( () => studio.OwnedWindows.OfType<ConfirmationDialog>().Any() || task.IsCompleted );
            InvokeTextDialogButton( studio.OwnedWindows.OfType<ConfirmationDialog>().Single(), confirmation, task );
        }
    }

    private static ProofingDiagnostic[] ReadProofingCandidates( StudioWindow studio, string command = "proof-check" )
    {
        var ( dialog, check ) = OpenViewDialog<ProofingResultsDialog>( studio, command );
        var candidates = ReadProofingCandidates( dialog );
        InvokeTextDialogButton( dialog, ControlsText.Cancel, check );
        return candidates;
    }

    private static ProofingDiagnostic[] ReadProofingCandidates( Window dialog ) =>
        [ .. dialog.GetVisualDescendants().OfType<ListBox>().Single().Items.OfType<ViewChoice<ProofingDiagnostic>>().Select( row => row.Value ) ];

    private void CheckIgnoreMatchingProofingIssues()
    {
        const string source = "<html xmlns='http://www.w3.org/1999/xhtml' lang='en'><head><title>Ignore</title></head><body>"
            + "<p>pаssage pаssage</p><p lang='fr'>pаssage</p></body></html>";
        var studio = OpenFirstProofingCandidate( source, 3 );
        foreach ( var choice in new[] { ControlsText.Cancel, UiText.RibbonIgnoreAll } )
        {
            var ( confirmation, command ) = OpenTextDialog<ConfirmationDialog>( studio, "ignore-all" );
            InvokeTextDialogButton( confirmation, choice, command );
            Check( studio.State.ProofingIgnoreRules.Count == ( choice == ControlsText.Cancel ? 0 : 1 ) );
        }
        var path = Path.Combine( TempDirectory, "proofing-ignore-rule.bookproof" );
        Pump( studio.SaveProjectToAsync( path ) );
        Pump( studio.LoadProjectLiveAsync( path ) );
        var remaining = ReadProofingCandidates( studio ).Single();
        Check( remaining is { Language: "fr", Evidence: "pаssage" } );
        Check( studio.State.ProofingIgnoreRules.Single().Language == "en" );
        Check( studio.Session.Project.After!.GetDocumentSource( "book.xhtml" ) == source );
        studio.CloseTestSession();
    }

    private void CheckIgnoreProofingOccurrence()
    {
        const string source = "<html xmlns='http://www.w3.org/1999/xhtml' lang='en'><head><title>Ignore</title></head><body>"
            + "<p>ﬀ first with several words between the two candidates and ﬀ second.</p></body></html>";
        var studio = OpenRevisionSource( source );
        CheckCandidates( 2 );
        Execute( studio, "proof-issue-next" );
        Execute( studio, "ignore-once" );
        CheckCandidates( 1 );
        var code = studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ];
        code.Text = code.Text.Replace( "ﬀ first", "ﬁ first", StringComparison.Ordinal );
        CheckCandidates( 2 );
        CloseUnchangedSource( studio, source );
        return;

        void CheckCandidates( int expected )
        {
            Check( ReadProofingCandidates( studio ).Length == expected );
        }
    }

    private void CheckProofingNavigation()
    {
        const string chapter = "<html xmlns='http://www.w3.org/1999/xhtml' lang='en'><head><title>Proofing</title></head><body>";
        const string first = chapter + "<p>ﬀ here.</p></body></html>";
        const string second = chapter + "<p>An exam-\nple with ﬃ.</p></body></html>";
        var studio = OpenTwoChapterRevision( first, second );
        var ( results, checking ) = OpenViewDialog<ProofingResultsDialog>( studio, "proof-check" );
        InvokeTextDialogButton( results, ControlsText.Cancel, checking );
        Execute( studio, "proof-filter-typography" );
        Execute( studio, "proof-issue-next" );
        var editors = studio.Views[ BookSide.Revision ].Editors;
        Check( studio.State.ActivePath == "book.xhtml" && editors[ "book.xhtml" ].SelectedText == "ﬀ" );
        Execute( studio, "proof-issue-next" );
        Check( studio.State.ActivePath == "second.xhtml" && editors[ "second.xhtml" ].SelectedText == "ﬃ" );
        Execute( studio, "proof-issue-previous" );
        Check( studio.State.ActivePath == "book.xhtml" );
        editors[ "book.xhtml" ].Text += "<!-- changed -->";
        Execute( studio, "proof-issue-next" );
        Check( studio.GlobalStatus.Text == ProofingText.ProofingQueueRequiresCheck && studio.State.ActivePath == "book.xhtml" );
        CheckTwoChapterSources( studio, first, second );
        studio.CloseTestSession();
    }

    private void CheckProofingRun()
    {
        const string text = "<html xmlns='http://www.w3.org/1999/xhtml' lang='en'><head><title>Proofing</title></head><body><p>Oﬃce.</p><p lang='fr'>Bonjour.</p></body></html>";
        var studio = OpenRevisionSource( text );
        var originalVersion = studio.Session.ChangeVersion;
        var ( dialog, command ) = OpenViewDialog<ProofingResultsDialog>( studio, "proof-check" );
        var folder = Path.Combine( Path.GetDirectoryName( studio.Appearance.SettingsPath )!, InstalledSpellingDictionaries.DirectoryName );
        var missing = UiText.Format( ProofingText.SpellingProofingUnavailable, "en, fr", folder );
        var summary = dialog.GetVisualDescendants().OfType<TextBlock>().FirstOrDefault( block => block.Text?.Contains( missing, StringComparison.Ordinal ) == true );
        Check( summary?.Text?.Contains( UiText.Format( ProofingText.GrammarProofingUnavailable, "fr" ), StringComparison.Ordinal ) == true );
        var candidates = dialog.GetVisualDescendants().OfType<ListBox>().Single().Items.OfType<ViewChoice<ProofingDiagnostic>>();
        Check( candidates.Single().Value.Range.Offset == text.IndexOf( 'ﬃ', StringComparison.Ordinal ) );
        InvokeTextDialogButton( dialog, ControlsText.Cancel, command );
        Check( studio.Session.ChangeVersion == originalVersion && studio.Session.Project.After!.GetDocumentSource( "book.xhtml" ) == text );

        // Issue #604 (commands no test named): Check grammar runs only the grammar provider, so the typography finding is not
        // listed and the missing French grammar is still reported; the book stays unchanged.
        var ( grammar, grammarCommand ) = OpenViewDialog<ProofingResultsDialog>( studio, "proof-grammar" );
        Check( grammar.GetVisualDescendants().OfType<TextBlock>().Any( block => block.Text?.Contains( UiText.Format( ProofingText.GrammarProofingUnavailable, "fr" ), StringComparison.Ordinal ) == true )
            && grammar.GetVisualDescendants().OfType<ListBox>().Single().Items.OfType<ViewChoice<ProofingDiagnostic>>().All( finding => finding.Value.Kind == ProofingDiagnosticKind.Grammar ),
            "Check grammar did not run only the grammar provider" );
        InvokeTextDialogButton( grammar, ControlsText.Cancel, grammarCommand );
        Check( studio.Session.ChangeVersion == originalVersion && studio.Session.Project.After!.GetDocumentSource( "book.xhtml" ) == text, "Check grammar changed the book" );
        studio.CloseTestSession();
    }

    private void CheckProofingOptions()
    {
        var studio = OpenRevision( LinkBook() );
        var before = studio.State.Proofing;
        var baseline = Snapshot( studio.Session.Project.After! );
        foreach ( var action in new[] { ControlsText.Cancel, ControlsText.Apply } )
        {
            var ( dialog, command ) = OpenViewDialog<ProofingSettingsDialog>( studio, "proof-options" );
            Find<ComboBox>( dialog, "ProofingDefaultScope" ).SelectedIndex = 1;
            Find<ComboBox>( dialog, "ProofingOcrProvider" ).SelectedIndex = 1;
            Find<CheckBox>( dialog, "ProofingGrammarEnabled" ).IsChecked = false;
            InvokeTextDialogButton( dialog, action, command );
            if ( action == ControlsText.Cancel )
            {
                Check( studio.State.Proofing == before );
            }
        }
        Check( studio.State.Proofing is { DefaultScope: ProofingScopeKind.Section, OcrProvider: OcrProofingProvider.Disabled, CheckGrammar: false } );
        Check( Preserved( studio.Session.Project.After!, baseline ) && studio.Session.HistoryCount == 0 );
        PlaceCodeCaret( studio, BookSide.Revision, "book.xhtml", "Alpha", 1 );
        Execute( studio, "proof-ocr" );
        Check( studio.GlobalStatus.Text == ProofingText.OcrProofingProviderUnavailable );
        var path = Path.Combine( TempDirectory, "proofing-options.bookproof" );
        Pump( studio.SaveProjectToAsync( path ) );
        Check( Completed( ReviewProject.LoadAsync( path ) ).Workspace.Proofing == studio.State.Proofing );
        studio.CloseTestSession();
    }

    private void InspectOcrCandidate()
    {
        const string first = "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>First</title></head><body><p>Keep well-\nknown intact.</p></body></html>";
        const string second = "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Other</title></head><body><p>An exam-\nple of a split word.</p></body></html>";
        var studio = OpenTwoChapterRevision( first, second );
        var code = PlaceCodeCaret( studio, BookSide.Revision, "book.xhtml", "Keep", 0 );
        var history = studio.Session.HistoryCount;
        var ( preview, command ) = OpenViewDialog<OcrFindingsDialog>( studio, "proof-ocr" );
        var row = preview.GetVisualDescendants().OfType<ListBox>().Single().Items.OfType<ViewChoice<DocumentLocation>>().Single();
        var offset = second.IndexOf( '-', StringComparison.Ordinal );
        Check( row.Value.Path == "second.xhtml" && row.Value.SourceOffset == offset && row.Caption.Contains( ProofingText.PossibleOcrLineWrap, StringComparison.Ordinal ) );
        InvokeTextDialogButton( preview, ControlsText.StyleUsageGoTo, command );
        Check( studio.Views[ BookSide.Revision ].Editors[ "second.xhtml" ].CaretOffset == offset );
        Check( code.Text == first && !studio.Session.HasDrafts && studio.Session.HistoryCount == history );
        CheckTwoChapterSources( studio, first, second );
        studio.CloseTestSession();
    }

    private void DetectSelectedLanguage()
    {
        const string passage = "this is the text that you and their readers would understand";
        const string mixed = "the text with several речи мешаног писма";
        const string source = "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Languages</title></head><body>"
            + "<p>Before " + passage + " after</p><p>" + mixed + "</p></body></html>";
        var studio = OpenRevisionSource( source );
        foreach ( var selection in new[] { mixed, "Before", passage } )
        {
            var code = PlaceCodeCaret( studio, BookSide.Revision, "book.xhtml", selection, 0 );
            var anchor = code.CaretOffset;
            new SourceSelection( anchor, anchor + selection.Length ).Restore( code, true );
            var ( dialog, command ) = OpenViewDialog<LanguageDetectionDialog>( studio, "detect-language" );
            var apply = dialog.GetVisualDescendants().OfType<Button>().Single( button => Equals( button.Content, ControlsText.Apply ) );
            Check( apply.IsEnabled == ( selection == passage ) && code.Text == source );
            InvokeTextDialogButton( dialog, apply.IsEnabled ? ControlsText.Apply : ControlsText.Cancel, command );
        }
        var result = XDocument.Parse( studio.Session.Project.After!.GetDocumentSource( "book.xhtml" ) );
        var target = result.Descendants().Single( node => node.Name.LocalName == HtmlTags.Span );
        Check( target.Value == passage && target.Attribute( "lang" )?.Value == "en" && target.Attribute( XNamespace.Xml + "lang" )?.Value == "en" );
        UndoRestoresChapter( studio, source );
        studio.CloseTestSession();
    }

    private void ReviewScopedLigatures()
    {
        const string chapter = "<html xmlns='http://www.w3.org/1999/xhtml' lang='en'><head><title>Text</title></head><body>";
        const string first = chapter + "<p>ﬀ <em>ﬁ</em> <span lang='fr'>ﬂ</span></p></body></html>";
        const string second = chapter + "<p>Oﬃce</p></body></html>";
        var studio = OpenTwoChapterRevision( first, second );
        var code = PlaceCodeCaret( studio, BookSide.Revision, "book.xhtml", "ﬀ", 0 );
        Execute( studio, "proof-scope-section" );
        var ( section, preview ) = OpenViewDialog<ScopedLigaturesDialog>( studio, "cleanup-ligatures" );
        Check( section.GetVisualDescendants().OfType<ListBox>().Single().Items.Count == 2 );
        InvokeTextDialogButton( section, ControlsText.Cancel, preview );
        Check( code.Text == first && studio.Session.Project.After!.GetDocumentSource( "second.xhtml" ) == second && !studio.Session.HasDrafts );

        Execute( studio, "proof-scope-book" );
        var ( whole, command ) = OpenViewDialog<ScopedLigaturesDialog>( studio, "cleanup-ligatures" );
        var findings = whole.GetVisualDescendants().OfType<ListBox>().Single();
        Check( findings.SelectedItems?.Count == 3 );
        findings.SelectedItems!.Remove( findings.Items.Single( item => item!.ToString()!.Contains( 'ﬀ' ) ) );
        InvokeTextDialogButton( whole, ControlsText.Apply, command );
        var updated = studio.Session.Project.After!;
        Check( updated.GetDocumentSource( "book.xhtml" ) == first.Replace( "<em>ﬁ</em>", "<em>fi</em>", StringComparison.Ordinal ) );
        Check( updated.GetDocumentSource( "second.xhtml" ) == second.Replace( "Oﬃce", "Office", StringComparison.Ordinal ) );
        Execute( studio, "undo" );
        CheckTwoChapterSources( studio, first, second );
        studio.CloseTestSession();
    }

    private void CheckTextTransform( string body, string start, string end, string command, string expected, bool skipFirst )
    {
        var studio = OpenRevisionSource( "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Text</title></head><body>" + body + "</body></html>" );
        var code = PlaceCodeCaret( studio, BookSide.Revision, "book.xhtml", start, 0 );
        var before = code.Text;
        new SourceSelection( before.IndexOf( end, StringComparison.Ordinal ) + end.Length, code.CaretOffset ).Restore( code, true );
        var operation = studio.ExecuteAsync( command );
        WaitForUi( () => ViewWindows<TextTransformDialog>( studio ).Any() || operation.IsCompleted );
        var dialog = ViewWindows<TextTransformDialog>( studio ).Single();
        Check( code.Text == before );
        if ( skipFirst )
        {
            var list = dialog.GetVisualDescendants().OfType<ListBox>().Single();
            Check( list.SelectedItems?.Count == 2 );
            list.SelectedItems!.Remove( list.Items[ 0 ] );
        }
        InvokeTextDialogButton( dialog, ControlsText.Apply, operation );
        Check( XDocument.Parse( code.Text ).Descendants().First( element => element.Name.LocalName == "p" ).Value == expected );
        Execute( studio, "undo" );
        Check( code.Text == before );
        studio.CloseTestSession();
    }

    private void NavigateLanguageRange()
    {
        const string source = "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Languages</title></head><body><p lang='sr-Latn'>Jedan</p><p lang='de'>Deutsch</p></body></html>";
        var studio = OpenRevisionSource( source );
        var code = PlaceCodeCaret( studio, BookSide.Revision, "book.xhtml", "Jedan", 0 );
        var original = code.Text;
        var ( dialog, command ) = OpenViewDialog<LanguageInventoryDialog>( studio, "book-languages" );
        var languages = dialog.GetVisualDescendants().OfType<ComboBox>().Single();
        languages.SelectedItem = languages.Items.OfType<ViewChoice<ContentLanguageUse[]>>().Single( group => group.Value[ 0 ].Language == "de" );
        InvokeTextDialogButton( dialog, ControlsText.StyleUsageGoTo, command );
        var active = studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ];
        Check( active.CaretOffset == original.IndexOf( "Deutsch", StringComparison.Ordinal ) && active.Text == original && !studio.Session.HasDrafts );
        studio.CloseTestSession();
    }

    private void DismissRepeatedPassage()
    {
        const string paragraph = "<p>An adjacent duplicate passage</p>";
        var studio = OpenRevisionSource( "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Repeat</title></head><body>" + paragraph + paragraph + paragraph + "</body></html>" );
        var code = PlaceCodeCaret( studio, BookSide.Revision, "book.xhtml", "adjacent", 0 );
        var source = code.Text;
        var ( dialog, command ) = OpenViewDialog<RepeatedTextDialog>( studio, "cleanup-repeated" );
        var list = dialog.GetVisualDescendants().OfType<ListBox>().Single();
        Check( list.ItemCount == 2 );
        dialog.GetVisualDescendants().OfType<Button>().Single( button => button.Name == "RepeatedDismiss" ).RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
        Check( list.ItemCount == 1 && code.Text == source );
        dialog.Close();
        Pump( command );
        Check( !studio.Session.HasDrafts );
        studio.CloseTestSession();
    }

    private void NavigateMixedScript()
    {
        var studio = OpenRevisionSource( "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Scripts</title></head><body><p lang='en'>Before pаssage</p></body></html>" );
        var code = PlaceCodeCaret( studio, BookSide.Revision, "book.xhtml", "Before", 0 );
        var expected = code.Text.IndexOf( "pаssage", StringComparison.Ordinal );
        var ( dialog, operation ) = OpenViewDialog<ScriptFindingsDialog>( studio, "cleanup-mixed" );
        var finding = dialog.GetVisualDescendants().OfType<ListBox>().Single().Items.OfType<ViewChoice<SourceTextRange>>().Single();
        Check( finding.Caption.Contains( "passage", StringComparison.Ordinal ) );
        InvokeTextDialogButton( dialog, ControlsText.StyleUsageGoTo, operation );
        Check( studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ].CaretOffset == expected && !studio.Session.HasDrafts );
        studio.CloseTestSession();
    }

    private static ( T Dialog, Task Operation ) OpenTextDialog<T>( StudioWindow studio, string command ) where T : Window
    {
        var operation = studio.ExecuteAsync( command );
        WaitForUi( () => studio.OwnedWindows.OfType<T>().Any() || operation.IsCompleted );
        return ( studio.OwnedWindows.OfType<T>().Single(), operation );
    }

    // #649, #677 and the owner direction of 2026-12-15 under #644: a dialog that a module owns is a view shown in the
    // application's dialog window, so a check finds that window by the type of the view it shows.
    private static ( Window Dialog, Task Operation ) OpenViewDialog<T>( StudioWindow studio, string command ) where T : DialogView
    {
        var operation = studio.ExecuteAsync( command );
        WaitForUi( () => ViewWindows<T>( studio ).Any() || operation.IsCompleted );
        return ( ViewWindows<T>( studio ).Single(), operation );
    }

    /// <summary>The open dialog windows of a studio that show a view of the given type.</summary>
    private static IEnumerable<Window> ViewWindows<T>( StudioWindow studio ) where T : DialogView =>
        studio.OwnedWindows.OfType<DialogViewWindow>().Where( window => window.Content is T );

    /// <summary>The module's view that a dialog window shows.</summary>
    private static T ViewOf<T>( Window dialog ) where T : DialogView => ( T ) dialog.Content!;

    private static void InvokeTextDialogButton( Window dialog, string label, Task operation )
    {
        dialog.GetVisualDescendants().OfType<Button>().Single( button => Equals( button.Content, label ) ).RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
        Pump( operation );
    }
}
