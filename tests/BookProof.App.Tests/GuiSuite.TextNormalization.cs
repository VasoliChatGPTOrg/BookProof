using Vipl.BookProof.Automation.Localization;

using CoreErrorText = Vipl.BookProof.Core.Localization.ErrorText;

namespace Vipl.BookProof.App.Tests;

// The text normalization review (#451): the Preparation ribbon's Normalize book text command over the shared Core previews,
// with its preview of every content document, its changes accepted one by one, the words left as written and the explicit Apply.
internal sealed partial class GuiSuite
{
    private const string FirstNormalizationChapter = "<p lang='sr'>Љубав и <i>Шекспир</i>ова драма, мысль.</p><p lang='sr-Latn'>Đorđe čita.</p>";
    private const string SecondNormalizationChapter = "<p lang='sr'>Ђорђе чита.</p>";

    private void TextNormalizationChecks()
    {
        // Issue #451 (Serbian script transformation via shared rules; preview exact before/after and warnings; explicit apply and
        // Undo; unchanged EPUB): the Preparation ribbon opens the review, whose preview of Cyrillic to Latin lists each word of both
        // chapters, keeps a word split by markup as one change, lists the foreign word left as written and changes nothing; a
        // rejected word stays as written, Apply writes the accepted ones as one Undo step, and the Original keeps its bytes.
        Test( "The Preparation ribbon opens the text normalization review, which previews each word with the words left as written and applies the accepted ones as one Undo step",
            () =>
        {
            var studio = OpenNormalizationBooks();
            var ( first, second ) = TransformChapters( studio );
            var baseline = TransformBaseline( studio );
            ShowPreparationRibbon( studio );
            Check( studio.CommandUnavailable( "print-normalize-text" ) is null && studio.Commands[ "print-normalize-text" ].All( control => control.IsEnabled ),
                "Normalize book text is not enabled for the open Revision" );
            var ( dialog, command ) = OpenViewDialog<TextNormalizationDialog>( studio, "print-normalize-text" );
            Check( Find<TextBlock>( dialog, "TransformStatus" ).Text == AutomationText.PreparationPreviewRequired && !Find<Button>( dialog, "TransformApply" ).IsEnabled
                && Find<ComboBox>( dialog, "NormalizationKind" ).SelectedIndex == ( int ) TextNormalizationKind.LatinToCyrillic,
                "The review did not open at the suggested normalization, waiting for a preview" );

            Find<ComboBox>( dialog, "NormalizationKind" ).SelectedIndex = ( int ) TextNormalizationKind.CyrillicToLatin;
            RunTransformDryRun( dialog );
            var transliteration = CoreErrorText.SerbianTransliterationChange;
            Check( Find<TextBlock>( dialog, "TransformStatus" ).Text == UiText.Format( AutomationText.PreparationSummary, 6, 2, 1 )
                && ChangeRows( dialog ).SequenceEqual( [ NormalizationRow( 1, "book.xhtml", "Љубав", "Ljubav" ),
                    NormalizationRow( 2, "book.xhtml", "и", "i" ),
                    NormalizationRow( 3, "book.xhtml", "Шекспир</i>ова", "Šekspir</i>ova" ),
                    NormalizationRow( 4, "book.xhtml", "драма", "drama" ),
                    NormalizationRow( 5, "second.xhtml", "Ђорђе", "Đorđe" ),
                    NormalizationRow( 6, "second.xhtml", "чита", "čita" ) ] ),
                "The preview did not list each Cyrillic word of both chapters: " + string.Join( " | ", ChangeRows( dialog ) ) );
            Check( NoteRows( dialog ).SequenceEqual( [ UiText.Format( AutomationText.PreparationNoteRow, "book.xhtml", "мысль", CoreErrorText.TransliterationOutsideAlphabet ) ] ),
                "The foreign word was not listed as left as written with its reason" );
            Check( PreviewLeftUnchanged( studio, baseline ), "The preview changed the Revision, a draft or the history" );
            Check( Compares( dialog, "Љубав", "Ljubav",
                UiText.Format( AutomationText.PreparationCompareChange, 1, transliteration, "book.xhtml", AutomationText.TransformChangeStateAccepted, AutomationText.NormalizationNoWarning ) ),
                "The first change was not compared in its source with its note" );

            var changes = Find<ListBox>( dialog, "TransformChanges" );
            changes.SelectedIndex = 1;
            ClickNamed( dialog, "TransformReject" );
            Check( AcceptedChanges( dialog ).SequenceEqual( [ 1, 3, 4, 5, 6 ] ) && CompareMarked( dialog, "TransformCompareAfter" ) == "и"
                && Find<TextBlock>( dialog, "TransformAcceptedCount" ).Text == UiText.Format( AutomationText.TransformAcceptedCount, 5, 6 ),
                "Rejecting one word did not leave it as written in the compare" );
            changes.SelectedIndex = 2;
            Check( CompareMarked( dialog, "TransformCompareBefore" ) == "Шекспир</i>ова" && CompareMarked( dialog, "TransformCompareAfter" ) == "Šekspir</i>ova",
                "The word split by markup was not compared as one change" );

            CheckReviewApplied( studio, dialog, command, baseline, UiText.Format( AutomationText.NormalizationApplied, 5, 2 ),
                [ ( "Љубав и <i>Шекспир</i>ова драма", "Ljubav и <i>Šekspir</i>ova drama" ) ], ( "Ђорђе чита", "Đorđe čita" ) );
            CheckApplyUndoRedo( studio, first, second );
            studio.CloseTestSession();
        } );

        // Issue #451 (opt-in lossy ASCII; preserve/smart/plain punctuation; output-only by default): ASCII spelling marks every change
        // with its lossy warning and lists the Cyrillic words it cannot spell; choosing another normalization makes the preview stale
        // until it runs again, the option for text without a language belongs to the script conversions only, and Cancel changes nothing.
        Test( "ASCII spelling warns on every change, another normalization makes the preview stale, and Cancel leaves the books, drafts and history as they were",
            () =>
        {
            var ( studio, baseline, dialog, command ) = OpenNormalizationReview();
            var kind = Find<ComboBox>( dialog, "NormalizationKind" );
            var unspecified = Find<CheckBox>( dialog, "NormalizationUnspecified" );
            Check( unspecified.IsEnabled && Find<TextBlock>( dialog, "NormalizationKindHelp" ).Text == AutomationText.NormalizationScriptHelp, "The script option or its help is not offered" );

            kind.SelectedIndex = ( int ) TextNormalizationKind.AsciiFolding;
            Check( !unspecified.IsEnabled && Find<TextBlock>( dialog, "NormalizationKindHelp" ).Text == AutomationText.NormalizationAsciiHelp, "ASCII spelling kept the script option" );
            RunTransformDryRun( dialog );
            var ascii = CoreErrorText.AsciiFoldingChange;
            Check( ChangeRows( dialog ).SequenceEqual( [ UiText.Format( AutomationText.NormalizationChangeWarned, NormalizationRow( 1, "book.xhtml", "Đorđe", "Djordje", ascii ) ),
                UiText.Format( AutomationText.NormalizationChangeWarned, NormalizationRow( 2, "book.xhtml", "čita", "cita", ascii ) ) ] )
                && Find<TextBlock>( dialog, "TransformCompareNote" ).Text == UiText.Format( AutomationText.PreparationCompareChange, 1, ascii, "book.xhtml",
                    AutomationText.TransformChangeStateAccepted, CoreErrorText.AsciiFoldingLossy )
                && NoteRows( dialog ).Length == 7 && NoteRows( dialog ).All( row => row.EndsWith( CoreErrorText.AsciiFoldingNoSpelling, StringComparison.Ordinal ) ),
                "ASCII spelling did not warn on each change or list the Cyrillic words: " + string.Join( " | ", ChangeRows( dialog ) ) );

            kind.SelectedIndex = ( int ) TextNormalizationKind.SmartPunctuation;
            Check( PreparationPreviewStale( dialog ) && NoteRows( dialog ).Length == 0,
                "Another normalization left the earlier preview to apply" );
            kind.SelectedIndex = ( int ) TextNormalizationKind.AsciiFolding;
            Check( Find<Button>( dialog, "TransformApply" ).IsEnabled && ChangeRows( dialog ).Length == 2, "Choosing the previewed normalization again did not restore its preview" );

            CheckReviewCanceled( studio, dialog, command, baseline );
            studio.CloseTestSession();
        } );

        // Issue #451 (malformed input; stale revision guard; output-only by default, never the Original): an invalid draft refuses
        // the preview with its reason and stays as written, a chapter edited after the preview refuses Apply unwritten, and without
        // a Revision the command is unavailable, so the read-only Original is never normalized.
        Test( "Text normalization refuses an invalid draft and a chapter changed after the preview, and needs a Revision",
            () =>
        {
            var ( studio, baseline, dialog, command ) = OpenNormalizationReview();
            CheckInvalidDraftRefusesPreview( studio, dialog, "book.xhtml" ).Discard();
            Find<ComboBox>( dialog, "NormalizationKind" ).SelectedIndex = ( int ) TextNormalizationKind.CyrillicToLatin;
            RunTransformDryRun( dialog );
            CheckStaleApplyRefused( studio, dialog, command, ( "Љубав", "Љубав моја" ), baseline );
            studio.CloseTestSession();
            CheckReviewNeedsRevision( NormalizationBook(), "print-normalize-text", "print-normalize-text" );
        } );
    }

    private StudioWindow OpenNormalizationBooks() => OpenBooks( NormalizationBook(), NormalizationBook() );

    /// <summary>Opens the normalization books and the review over them, with the baseline the review must keep until Apply.</summary>
    private ( StudioWindow Studio, ReviewBaseline Baseline, Window Dialog, Task Command ) OpenNormalizationReview()
    {
        var studio = OpenNormalizationBooks();
        var ( baseline, dialog, command ) = OpenReview<TextNormalizationDialog>( studio, "print-normalize-text" );
        return ( studio, baseline, dialog, command );
    }

    /// <summary>The navigation book whose chapters hold Serbian Cyrillic with a word split by markup and a Russian word, and Serbian Latin.</summary>
    private Book NormalizationBook()
    {
        var book = NavigationBook();
        Pump( book.ReplaceDocumentSourceAsync( "book.xhtml", TransformRuleSource( FirstNormalizationChapter ) ) );
        Pump( book.ReplaceDocumentSourceAsync( "second.xhtml", TransformRuleSource( SecondNormalizationChapter ) ) );
        return book;
    }

    /// <summary>The row of an accepted change of a normalization, by default the Serbian transliteration.</summary>
    private static string NormalizationRow( int number, string path, string before, string after, string? kind = null ) =>
        UiText.Format( AutomationText.TransformChangeAccepted, number, kind ?? CoreErrorText.SerbianTransliterationChange, path, before, after );

    private static string[] NoteRows( Window dialog ) => [ .. Find<ListBox>( dialog, "PreparationNotes" ).Items.OfType<string>() ];
}
