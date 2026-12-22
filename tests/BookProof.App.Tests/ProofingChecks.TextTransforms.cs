using System.Xml.Linq;
using Vipl.BookProof.Proofing.Localization;

namespace Vipl.BookProof.App.Tests;

public sealed partial class ProofingChecks
{
    private StudioWindow OpenFirstProofingCandidate( string source, int expectedCount )
    {
        var studio = OpenRevisionSource( source );
        Assert.True( ReadProofingCandidates( studio ).Length == expectedCount );
        Execute( studio, "proof-issue-next" );
        return studio;
    }

    [ AvaloniaFact( DisplayName = "Replacing one confirmed proofing suggestion retains markup and the remaining queue" ) ]
    public void CheckProofingReplacement()
    {
        const string source = "<html xmlns='http://www.w3.org/1999/xhtml' lang='en'><head><title>Proofing</title></head><body>"
            + "<p><em id='term'>ﬀ</em> and ﬃ</p></body></html>";
        var studio = OpenFirstProofingCandidate( source, 2 );
        foreach ( var answer in new[] { ControlsText.Cancel, ControlsText.Apply } )
        {
            var ( dialog, command ) = OpenViewDialog<ConfirmationDialog>( studio, "replace-proof-issue" );
            InvokeTextDialogButton( dialog, answer, command );
            var expected = answer == ControlsText.Apply ? source.Replace( 'ﬀ'.ToString(), "ff", StringComparison.Ordinal ) : source;
            Assert.True( studio.Session.Project.After!.GetDocumentSource( "book.xhtml" ) == expected );
        }
        Assert.True( ReadProofingCandidates( studio, "issue-navigation" ).Single().Suggestion is { Before: "ﬃ", After: "ffi" } );
        UndoRestoresChapter( studio, source );
    }

    [ AvaloniaFact( DisplayName = "Disabling a proofing rule leaves other current candidates available and persists across reopen" ) ]
    public void CheckProofingRules()
    {
        const string source = "<html xmlns='http://www.w3.org/1999/xhtml' lang='en'><head><title>Rules</title></head><body><p>ﬀ and exam-\nple.</p></body></html>";
        var studio = OpenRevisionSource( source );
        Assert.Equal( 2, ReadProofingCandidates( studio ).Length );
        foreach ( var answer in new[] { ControlsText.Cancel, ControlsText.Apply } )
        {
            var ( dialog, command ) = OpenViewDialog<ProofingRulesDialog>( studio, "proof-rules" );
            var rule = dialog.GetVisualDescendants().OfType<CheckBox>().Single( box => Equals( box.Content, ProofingText.ProofingLigatureRule ) );
            rule.IsChecked = false;
            InvokeTextDialogButton( dialog, answer, command );
            Assert.True( studio.State.DisabledProofingRules.Count == ( answer == ControlsText.Cancel ? 0 : 1 ) );
        }
        Assert.Equal( OcrArtifact.LineWrap, ReadProofingCandidates( studio, "issue-navigation" ).Single().OcrArtifact );
        ReopenProject( studio, "proofing-rules.bookproof" );
        Assert.Equal( OcrArtifact.LineWrap, ReadProofingCandidates( studio ).Single().OcrArtifact );
        CloseUnchangedSource( studio, source );
    }

    [ AvaloniaFact( DisplayName = "Proofing exclusion persists across reopen without altering author language or nearby findings" ) ]
    public void CheckProofingExclusion()
    {
        const string source = "<html xmlns='http://www.w3.org/1999/xhtml' lang='en'><head><title>Scope</title></head><body><p>First ﬀ, then ﬃ.</p></body></html>";
        var studio = OpenRevisionSource( source );
        Pick( 0 );
        var path = Path.Combine( TempDirectory, "proofing-exclusion.bookproof" );
        Pump( studio.SaveProjectToAsync( path ) );
        Pump( studio.LoadProjectLiveAsync( path ) );
        var result = ReadProofingCandidates( studio ).Single();
        Assert.True( result is { MatchText: "ﬃ", Language: "en" } );
        Assert.True( studio.State.ProofingExclusions.Single().Start == source.IndexOf( 'ﬀ', StringComparison.Ordinal ) );

        Pick( 1 );
        Assert.True( ReadProofingCandidates( studio ).Length == 2 && studio.State.ProofingExclusions.Count == 0 );
        CloseUnchangedSource( studio, source );
        return;

        void Pick( int option )
        {
            var editor = PlaceCodeCaret( studio, BookSide.Revision, "book.xhtml", "ﬀ", 0 );
            var offset = editor.CaretOffset;
            new SourceSelection( offset, offset + 1 ).Restore( editor, true );
            var ( dialog, command ) = OpenViewDialog<TextChoiceDialog>( studio, "proof-no-language" );
            dialog.GetVisualDescendants().OfType<ComboBox>().Single().SelectedIndex = option;
            InvokeTextDialogButton( dialog, ControlsText.Apply, command );
        }
    }

    [ AvaloniaFact( DisplayName = "Manage ignores reveals current source and restores candidates only after confirmed removal" ) ]
    public void CheckManageProofingIgnores()
    {
        const string source = "<html xmlns='http://www.w3.org/1999/xhtml' lang='en'><head><title>Ignore</title></head><body><p>ﬀ and ﬃ</p></body></html>";
        var studio = OpenRevisionSource( source );
        var editor = PlaceCodeCaret( studio, BookSide.Revision, "book.xhtml", "ﬀ", 0 );
        studio.State.ProofingIgnoreRules.AddRange( [ new( null, "ﬀ", "en", ProofingScopeKind.Book ), new( null, "ﬃ", "en", ProofingScopeKind.Book ) ] );
        Assert.Empty( ReadProofingCandidates( studio ) );
        var ( locations, reveal ) = OpenViewDialog<ProofingIgnoreDialog>( studio, "manage-ignore" );
        InvokeTextDialogButton( locations, ControlsText.StyleUsageGoTo, reveal );
        Assert.True( editor.CaretOffset == source.IndexOf( 'ﬀ', StringComparison.Ordinal ) );

        Remove( ProofingText.RemoveProofingIgnore, ControlsText.Cancel );
        Assert.Equal( 2, studio.State.ProofingIgnoreRules.Count );
        Remove( ProofingText.RemoveProofingIgnore, ProofingText.RemoveProofingIgnore );
        Assert.Single( ReadProofingCandidates( studio ) );
        Remove( ProofingText.RemoveAllProofingIgnores, ProofingText.RemoveAllProofingIgnores );
        Assert.Equal( 2, ReadProofingCandidates( studio ).Length );
        CloseUnchangedSource( studio, source );
        return;

        void Remove( string command, string confirmation )
        {
            var ( dialog, task ) = OpenViewDialog<ProofingIgnoreDialog>( studio, "manage-ignore" );
            dialog.GetVisualDescendants().OfType<Button>().Single( button => Equals( button.Content, command ) ).RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
            WaitForUi( () => ViewWindows<ConfirmationDialog>( studio ).Any() || task.IsCompleted );
            InvokeTextDialogButton( ViewWindows<ConfirmationDialog>( studio ).Single(), confirmation, task );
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

    [ AvaloniaFact( DisplayName = "Ignore all persists a rule and leaves the same OCR word visible in another language" ) ]
    public void CheckIgnoreMatchingProofingIssues()
    {
        const string source = "<html xmlns='http://www.w3.org/1999/xhtml' lang='en'><head><title>Ignore</title></head><body>"
            + "<p>pаssage pаssage</p><p lang='fr'>pаssage</p></body></html>";
        var studio = OpenFirstProofingCandidate( source, 3 );
        foreach ( var choice in new[] { ControlsText.Cancel, ProofingText.RibbonIgnoreAll } )
        {
            var ( confirmation, command ) = OpenViewDialog<ConfirmationDialog>( studio, "ignore-all" );
            InvokeTextDialogButton( confirmation, choice, command );
            Assert.True( studio.State.ProofingIgnoreRules.Count == ( choice == ControlsText.Cancel ? 0 : 1 ) );
        }
        var path = Path.Combine( TempDirectory, "proofing-ignore-rule.bookproof" );
        Pump( studio.SaveProjectToAsync( path ) );
        Pump( studio.LoadProjectLiveAsync( path ) );
        var remaining = ReadProofingCandidates( studio ).Single();
        Assert.True( remaining is { Language: "fr", Evidence: "pаssage" } );
        Assert.Equal( "en", studio.State.ProofingIgnoreRules.Single().Language );
        Assert.True( studio.Session.Project.After!.GetDocumentSource( "book.xhtml" ) == source );
    }

    [ AvaloniaFact( DisplayName = "Ignore once suppresses only the selected finding and expires after its source changes" ) ]
    public void CheckIgnoreProofingOccurrence()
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
            Assert.True( ReadProofingCandidates( studio ).Length == expected );
        }
    }

    [ AvaloniaFact( DisplayName = "Proofing navigation selects exact cross-chapter ranges and refuses stale findings" ) ]
    public void CheckProofingNavigation()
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
        Assert.True( studio.State.ActivePath == "book.xhtml" && editors[ "book.xhtml" ].SelectedText == "ﬀ" );
        Execute( studio, "proof-issue-next" );
        Assert.True( studio.State.ActivePath == "second.xhtml" && editors[ "second.xhtml" ].SelectedText == "ﬃ" );
        Execute( studio, "proof-issue-previous" );
        Assert.Equal( "book.xhtml", studio.State.ActivePath );
        editors[ "book.xhtml" ].Text += "<!-- changed -->";
        Execute( studio, "proof-issue-next" );
        Assert.True( studio.GlobalStatus.Text == ProofingText.ProofingQueueRequiresCheck && studio.State.ActivePath == "book.xhtml" );
        CheckTwoChapterSources( studio, first, second );
    }

    [ AvaloniaFact( DisplayName = "Check runs available proofing engines and reports missing providers without applying changes" ) ]
    public void CheckProofingRun()
    {
        const string text = "<html xmlns='http://www.w3.org/1999/xhtml' lang='en'><head><title>Proofing</title></head><body><p>Oﬃce.</p><p lang='fr'>Bonjour.</p></body></html>";
        var studio = OpenRevisionSource( text );
        var originalVersion = studio.Session.ChangeVersion;
        var ( dialog, command ) = OpenViewDialog<ProofingResultsDialog>( studio, "proof-check" );
        var folder = Path.Combine( Path.GetDirectoryName( studio.Appearance.SettingsPath )!, InstalledSpellingDictionaries.DirectoryName );
        var missing = UiText.Format( ProofingText.SpellingProofingUnavailable, "en, fr", folder );
        var summary = dialog.GetVisualDescendants().OfType<TextBlock>().FirstOrDefault( block => block.Text?.Contains( missing, StringComparison.Ordinal ) == true );
        Assert.Contains( UiText.Format( ProofingText.GrammarProofingUnavailable, "fr" ), summary?.Text, StringComparison.Ordinal );
        var candidates = dialog.GetVisualDescendants().OfType<ListBox>().Single().Items.OfType<ViewChoice<ProofingDiagnostic>>();
        Assert.True( candidates.Single().Value.Range.Offset == text.IndexOf( 'ﬃ', StringComparison.Ordinal ) );
        InvokeTextDialogButton( dialog, ControlsText.Cancel, command );
        Assert.True( studio.Session.ChangeVersion == originalVersion && studio.Session.Project.After!.GetDocumentSource( "book.xhtml" ) == text );

        // Issue #604 (commands no test named): Check grammar runs only the grammar provider, so the typography finding is not
        // listed and the missing French grammar is still reported; the book stays unchanged.
        var ( grammar, grammarCommand ) = OpenViewDialog<ProofingResultsDialog>( studio, "proof-grammar" );
        Assert.True( grammar.GetVisualDescendants().OfType<TextBlock>().Any( block => block.Text?.Contains( UiText.Format( ProofingText.GrammarProofingUnavailable, "fr" ), StringComparison.Ordinal ) == true )
            && grammar.GetVisualDescendants().OfType<ListBox>().Single().Items.OfType<ViewChoice<ProofingDiagnostic>>().All( finding => finding.Value.Kind == ProofingDiagnosticKind.Grammar ),
            "Check grammar did not run only the grammar provider" );
        InvokeTextDialogButton( grammar, ControlsText.Cancel, grammarCommand );
        Assert.True( studio.Session.ChangeVersion == originalVersion && studio.Session.Project.After!.GetDocumentSource( "book.xhtml" ) == text, "Check grammar changed the book" );
    }

    [ AvaloniaFact( DisplayName = "Proofing settings persist the chosen scope and engine availability without editing the book" ) ]
    public void CheckProofingOptions()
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
                Assert.True( studio.State.Proofing == before );
            }
        }
        Assert.True( studio.State.Proofing is { DefaultScope: ProofingScopeKind.Section, OcrProvider: OcrProofingProvider.Disabled, CheckGrammar: false } );
        Assert.True( Preserved( studio.Session.Project.After!, baseline ) && studio.Session.HistoryCount == 0 );
        PlaceCodeCaret( studio, BookSide.Revision, "book.xhtml", "Alpha", 1 );
        Execute( studio, "proof-ocr" );
        Assert.True( studio.GlobalStatus.Text == ProofingText.OcrProofingProviderUnavailable );
        var path = Path.Combine( TempDirectory, "proofing-options.bookproof" );
        Pump( studio.SaveProjectToAsync( path ) );
        Assert.True( Completed( ReviewProject.LoadAsync( path ) ).Workspace.Proofing == studio.State.Proofing );
    }

    [ AvaloniaFact( DisplayName = "OCR proofing finds a possible split word in a second chapter without editing either chapter" ) ]
    public void InspectOcrCandidate()
    {
        const string first = "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>First</title></head><body><p>Keep well-\nknown intact.</p></body></html>";
        const string second = "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Other</title></head><body><p>An exam-\nple of a split word.</p></body></html>";
        var studio = OpenTwoChapterRevision( first, second );
        var code = PlaceCodeCaret( studio, BookSide.Revision, "book.xhtml", "Keep", 0 );
        var history = studio.Session.HistoryCount;
        var ( preview, command ) = OpenViewDialog<OcrFindingsDialog>( studio, "proof-ocr" );
        var row = preview.GetVisualDescendants().OfType<ListBox>().Single().Items.OfType<ViewChoice<DocumentLocation>>().Single();
        var offset = second.IndexOf( '-', StringComparison.Ordinal );
        Assert.True( row.Value.Path == "second.xhtml" && row.Value.SourceOffset == offset && row.Caption.Contains( ProofingText.PossibleOcrLineWrap, StringComparison.Ordinal ) );
        InvokeTextDialogButton( preview, ControlsText.StyleUsageGoTo, command );
        Assert.True( studio.Views[ BookSide.Revision ].Editors[ "second.xhtml" ].CaretOffset == offset );
        Assert.True( code.Text == first && !studio.Session.HasDrafts && studio.Session.HistoryCount == history );
        CheckTwoChapterSources( studio, first, second );
    }

    [ AvaloniaFact( DisplayName = "Local language detection requires acceptance and abstains on mixed or short selections" ) ]
    public void DetectSelectedLanguage()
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
            Assert.True( apply.IsEnabled == ( selection == passage ) && code.Text == source );
            InvokeTextDialogButton( dialog, apply.IsEnabled ? ControlsText.Apply : ControlsText.Cancel, command );
        }
        var result = XDocument.Parse( studio.Session.Project.After!.GetDocumentSource( "book.xhtml" ) );
        var target = result.Descendants().Single( node => node.Name.LocalName == HtmlTags.Span );
        Assert.True( target.Value == passage && target.Attribute( "lang" )?.Value == "en" && target.Attribute( XNamespace.Xml + "lang" )?.Value == "en" );
        UndoRestoresChapter( studio, source );
    }

    [ AvaloniaFact( DisplayName = "Review ligatures respect scope and language, and undo accepted edits across files together" ) ]
    public void ReviewScopedLigatures()
    {
        const string chapter = "<html xmlns='http://www.w3.org/1999/xhtml' lang='en'><head><title>Text</title></head><body>";
        const string first = chapter + "<p>ﬀ <em>ﬁ</em> <span lang='fr'>ﬂ</span></p></body></html>";
        const string second = chapter + "<p>Oﬃce</p></body></html>";
        var studio = OpenTwoChapterRevision( first, second );
        var code = PlaceCodeCaret( studio, BookSide.Revision, "book.xhtml", "ﬀ", 0 );
        Execute( studio, "proof-scope-section" );
        var ( section, preview ) = OpenViewDialog<ScopedLigaturesDialog>( studio, "cleanup-ligatures" );
        Assert.Equal( 2, section.GetVisualDescendants().OfType<ListBox>().Single().Items.Count );
        InvokeTextDialogButton( section, ControlsText.Cancel, preview );
        Assert.True( code.Text == first && studio.Session.Project.After!.GetDocumentSource( "second.xhtml" ) == second && !studio.Session.HasDrafts );

        Execute( studio, "proof-scope-book" );
        var ( whole, command ) = OpenViewDialog<ScopedLigaturesDialog>( studio, "cleanup-ligatures" );
        var findings = whole.GetVisualDescendants().OfType<ListBox>().Single();
        Assert.Equal( 3, findings.SelectedItems?.Count );
        findings.SelectedItems!.Remove( findings.Items.Single( item => item!.ToString()!.Contains( 'ﬀ' ) ) );
        InvokeTextDialogButton( whole, ControlsText.Apply, command );
        var updated = studio.Session.Project.After!;
        Assert.True( updated.GetDocumentSource( "book.xhtml" ) == first.Replace( "<em>ﬁ</em>", "<em>fi</em>", StringComparison.Ordinal ) );
        Assert.True( updated.GetDocumentSource( "second.xhtml" ) == second.Replace( "Oﬃce", "Office", StringComparison.Ordinal ) );
        Execute( studio, "undo" );
        CheckTwoChapterSources( studio, first, second );
    }

    [ AvaloniaTheory ]
    [ InlineData( "<p lang='de'><em>Stra</em>ße</p>", "Stra", "ße", "case-upper", "STRASSE", false,
        TestDisplayName = "Case preview converts German sharp S with backward selection and one Undo" ) ]
    // Issue #604 (commands no test named): Change case offers every case; its first preview, sentence case, applies.
    [ InlineData( "<p>mixed CASE text</p>", "mixed", "text", "change-case", "Mixed case text", false,
        TestDisplayName = "Change case previews every case and applies the first, sentence case, in one Undo" ) ]
    [ InlineData( "<p>c\u030cita</p>", "c\u030c", "ita", "cleanup-unicode", "čita", false,
        TestDisplayName = "Unicode normalization previews selected author text and removes no markup" ) ]
    [ InlineData( "<p>ﬀ <em>ﬁ</em> co\u00adpy</p>", "ﬀ", "ﬁ", "expand-ligatures", "ﬀ fi co\u00adpy", true,
        TestDisplayName = "Ligature preview converts only the selected occurrence and preserves discretionary characters" ) ]
    [ InlineData( "<p>Keep together  now</p>", "Keep", "now", "cleanup-whitespace", "Keep together now", false,
        TestDisplayName = "Whitespace preview collapses selected Unicode spaces and retains nonbreaking spacing" ) ]
    [ InlineData( "<p lang='en'>pаssage tеxt</p>", "pаssage", "tеxt", "cleanup-confusables", "pаssage text", true,
        TestDisplayName = "Confusable preview changes the approved Cyrillic lookalike and leaves the rejected one" ) ]
    [ InlineData( "<p lang='sr'>Njegoš i ljubav</p>", "Njegoš", "ljubav", "transliterate-to-cyrillic", "Његош и љубав", false,
        TestDisplayName = "Transliteration changes the chosen Serbian range and Undo restores it verbatim" ) ]
    [ InlineData( "<p>exam-\nple and para-\ngraph</p>", "exam", "graph", "dehyphenate", "exam-\nple and paragraph", true,
        TestDisplayName = "OCR dehyphenation can reject one proposed line join" ) ]
    public void CheckTextTransform( string body, string start, string end, string command, string expected, bool skipFirst )
    {
        var studio = OpenRevisionSource( "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Text</title></head><body>" + body + "</body></html>" );
        var code = PlaceCodeCaret( studio, BookSide.Revision, "book.xhtml", start, 0 );
        var before = code.Text;
        new SourceSelection( before.IndexOf( end, StringComparison.Ordinal ) + end.Length, code.CaretOffset ).Restore( code, true );
        var operation = studio.ExecuteAsync( command );
        WaitForUi( () => ViewWindows<TextTransformDialog>( studio ).Any() || operation.IsCompleted );
        var dialog = ViewWindows<TextTransformDialog>( studio ).Single();
        Assert.True( code.Text == before );
        if ( skipFirst )
        {
            var list = dialog.GetVisualDescendants().OfType<ListBox>().Single();
            Assert.Equal( 2, list.SelectedItems?.Count );
            list.SelectedItems!.Remove( list.Items[ 0 ] );
        }
        InvokeTextDialogButton( dialog, ControlsText.Apply, operation );
        Assert.True( XDocument.Parse( code.Text ).Descendants().First( element => element.Name.LocalName == "p" ).Value == expected );
        Execute( studio, "undo" );
        Assert.True( code.Text == before );
    }

    [ AvaloniaFact( DisplayName = "Language inventory opens the selected content range without editing the book" ) ]
    public void NavigateLanguageRange()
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
        Assert.True( active.CaretOffset == original.IndexOf( "Deutsch", StringComparison.Ordinal ) && active.Text == original && !studio.Session.HasDrafts );
    }

    [ AvaloniaFact( DisplayName = "Dismissing one repeated passage leaves the other finding and the draft intact" ) ]
    public void DismissRepeatedPassage()
    {
        const string paragraph = "<p>An adjacent duplicate passage</p>";
        var studio = OpenRevisionSource( "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Repeat</title></head><body>" + paragraph + paragraph + paragraph + "</body></html>" );
        var code = PlaceCodeCaret( studio, BookSide.Revision, "book.xhtml", "adjacent", 0 );
        var source = code.Text;
        var ( dialog, command ) = OpenViewDialog<RepeatedTextDialog>( studio, "cleanup-repeated" );
        var list = dialog.GetVisualDescendants().OfType<ListBox>().Single();
        Assert.Equal( 2, list.ItemCount );
        dialog.GetVisualDescendants().OfType<Button>().Single( button => button.Name == "RepeatedDismiss" ).RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
        Assert.True( list.ItemCount == 1 && code.Text == source );
        dialog.Close();
        Pump( command );
        Assert.False( studio.Session.HasDrafts );
    }

    [ AvaloniaFact( DisplayName = "Mixed script suggestions navigate to the original word without editing it" ) ]
    public void NavigateMixedScript()
    {
        var studio = OpenRevisionSource( "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Scripts</title></head><body><p lang='en'>Before pаssage</p></body></html>" );
        var code = PlaceCodeCaret( studio, BookSide.Revision, "book.xhtml", "Before", 0 );
        var expected = code.Text.IndexOf( "pаssage", StringComparison.Ordinal );
        var ( dialog, operation ) = OpenViewDialog<ScriptFindingsDialog>( studio, "cleanup-mixed" );
        var finding = dialog.GetVisualDescendants().OfType<ListBox>().Single().Items.OfType<ViewChoice<SourceTextRange>>().Single();
        Assert.True( finding.Caption.Contains( "passage", StringComparison.Ordinal ) );
        InvokeTextDialogButton( dialog, ControlsText.StyleUsageGoTo, operation );
        Assert.True( studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ].CaretOffset == expected && !studio.Session.HasDrafts );
    }
}
