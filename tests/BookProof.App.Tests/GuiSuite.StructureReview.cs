using Avalonia.Automation;
using Vipl.BookProof.Automation.Localization;
using CoreErrorText = Vipl.BookProof.Core.Localization.ErrorText;

namespace Vipl.BookProof.App.Tests;

// The structure detection review (#453): the Preparation ribbon's Detect chapters and Page break rules commands over the Core
// structure detection, with the profile's chapter, break, start, image and contents level settings previewed as a list of matches
// with their source anchors, and Store settings keeping them in the print profile without changing the book.
internal sealed partial class GuiSuite
{
    private const string FirstStructureChapter = "<h1 id='c1'>Prvo poglavlje</h1>\n<img src='naslovna.png' alt=''/>\n<p class='start'>Почетак читања</p>\n<hr class='scena'/>\n<h2>Deo prvi</h2>";
    private const string SecondStructureChapter = "<h1>Друго поглавље</h1>\n<p>Kraj.</p>";

    private void StructureReviewChecks()
    {
        // Issue #453 (matched-element preview/count; chapter markers None/Rule/Break/Both/Recto/Verso and start anchor; stable
        // anchors; exact break parity; separate output chapter detection from canonical TOC changes; Undo only for explicit
        // canonical apply): Detect chapters opens the review at the profile's settings; a preview lists every match in reading
        // order with document, line, column, element and fragment and shows it in its source without changing anything; Store
        // settings keeps the settings in the print profile as one inspector step that Undo and Redo move, and the book, its
        // contents and its history stay as they were.
        Test( "Detect chapters previews the structure settings as anchored matches without a change and stores them in the print profile as one inspector Undo step",
            () =>
        {
            var studio = OpenStructureBooks();
            var baseline = TransformBaseline( studio );
            var profile = studio.PrintSettings.Profile;
            var ( dialog, command ) = OpenFromPreparationRibbon<StructureDetectionDialog>( studio, "print-detect-chapters" );
            Check( Find<TextBox>( dialog, "StructureChapterXpath" ).Text == "//h1 | //h2" && SelectedMark( dialog ) == ChapterMark.None
                && Find<TextBox>( dialog, "StructureLevelXpath3" ).Text == "//h3" && Find<CheckBox>( dialog, "StructureRemoveFirstImage" ).IsChecked == false
                && Find<TextBlock>( dialog, "TransformStatus" ).Text == AutomationText.StructurePreviewRequired && !Find<Button>( dialog, "TransformApply" ).IsEnabled
                && !dialog.GetVisualDescendants().Contains( Find<Button>( dialog, "TransformAccept" ) ) && StructureFieldsNamed( dialog ),
                "The review did not open at the profile's settings with named fields and no decisions" );

            EnterFixtureStructure( dialog );
            var rows = ChangeRows( dialog );
            Check( rows.Length == 8 && Find<TextBlock>( dialog, "TransformStatus" ).Text == UiText.Format( AutomationText.StructureSummary, 2, 1, "2 / 1 / 0", 0 )
                && rows[ 0 ] == StructureRow( studio, 1, ChapterRole( UiText.Format( AutomationText.StructureRuleAbove, AutomationText.StructureBreakPage ) ), "book.xhtml", "<h1", "h1", "c1", "Prvo poglavlje" )
                && rows[ 2 ] == StructureRow( studio, 3, UiText.Format( AutomationText.StructureRoleRemovedImage, "naslovna.png" ), "book.xhtml", "<img", "img", "/html/body[1]/img[1]", "" )
                && rows[ 3 ] == StructureRow( studio, 4, AutomationText.StructureRoleStart, "book.xhtml", "<p class", "p", "/html/body[1]/p[1]", "Почетак читања" )
                && rows[ 4 ] == StructureRow( studio, 5, UiText.Format( AutomationText.StructureRolePageBreak, AutomationText.StructureBreakPage ), "book.xhtml", "<hr", "hr", "/html/body[1]/hr[1]", "" )
                && rows[ 7 ] == StructureRow( studio, 8, UiText.Format( AutomationText.StructureRoleLevel, 1 ), "second.xhtml", "<h1", "h1", "/html/body[1]/h1[1]", "Друго поглавље" ),
                "The preview did not list each match in reading order with its anchor: " + string.Join( " | ", rows ) );
            Check( PreviewLeftUnchanged( studio, baseline ) && studio.PrintSettings.Profile == profile, "The preview changed the Revision, a draft, the history or the profile" );

            Find<ListBox>( dialog, "TransformChanges" ).SelectedIndex = 4;
            var ( line, column ) = StructureSourcePosition( studio, "book.xhtml", "<hr" );
            Check( CompareMarked( dialog, "TransformCompareBefore" ).StartsWith( "<hr", StringComparison.Ordinal ) && CompareMarked( dialog, "TransformCompareBefore" ).EndsWith( '>' )
                && Find<TextBlock>( dialog, "TransformCompareNote" ).Text == UiText.Format( AutomationText.StructureMatchNote, 5, UiText.Format( AutomationText.StructureRolePageBreak, AutomationText.StructureBreakPage ),
                    "book.xhtml", line, column, "hr", "/html/body[1]/hr[1]" ),
                "The selected match was not shown at its start tag in the source: " + Find<TextBlock>( dialog, "TransformCompareNote" ).Text );

            InvokeTextDialogButton( dialog, AutomationText.StructureApply, command );
            var panel = studio.PrintSettings;
            var stored = panel.Profile;
            Check( StructureStored( stored ) == "chapterXpath=//h1; chapterMark=both; breakXpath=//hr; startXpath=//p[@class='start']; removeFirstImage=true; tocLevel3="
                && PrintProfileFile.Parse( studio.State.PrintProfile! ) == stored && studio.GlobalStatus.Text == AutomationText.StructureSettingsStored,
                "Store settings did not keep exactly the changed settings in the project's print profile: " + StructureStored( stored ) );
            Check( BooksAndHistoryKept( studio, baseline ),
                "Storing the structure settings changed a book, a draft or the history" );
            Check( panel.UndoChange() && panel.Profile == profile && !panel.UndoChange() && panel.RedoChange() && panel.Profile == stored,
                "The stored settings were not one step that the inspector's Undo and Redo move" );
            studio.CloseTestSession();
        } );

        // Issue #453 (validate invalid XPath; safe bounded XPath evaluator): Page break rules opens the same review; an invalid
        // expression and a contents level over the match limit refuse the preview with their localized reasons, a changed setting
        // makes the preview stale, a review that changes no setting stores nothing, and Cancel changes nothing.
        Test( "Page break rules refuses an invalid or over-limit expression, marks a changed setting stale, stores nothing unchanged and Cancel changes nothing",
            () =>
        {
            var studio = OpenStructureBooks( crowded: true );
            ShowPreparationRibbon( studio );
            var ( baseline, dialog, command ) = OpenReview<StructureDetectionDialog>( studio, "print-page-break-rules" );
            Find<TextBox>( dialog, "StructureChapterXpath" ).Text = "//h1[";
            RunTransformDryRun( dialog );
            CheckRefusalCorrected( dialog, CoreErrorText.Format( PreparationText.XPathExpressionNotValid, "//h1[" ), Find<TextBox>( dialog, "StructureChapterXpath" ), "//h1", 5 );
            Find<TextBox>( dialog, "StructureLevelXpath3" ).Text = "//span";
            RunTransformDryRun( dialog );
            CheckRefusalCorrected( dialog,
                CoreErrorText.Format( PreparationText.XPathMatchLimitReached, "//span", StructureDetection.MaximumMatchesPerDocument, StructureDetection.MaximumMatches ),
                Find<TextBox>( dialog, "StructureLevelXpath3" ),
                "//h3",
                5 );
            Find<ComboBox>( dialog, "StructureChapterMark" ).SelectedIndex = ( int ) ChapterMark.Recto;
            Check( Find<TextBlock>( dialog, "TransformStatus" ).Text == AutomationText.StructurePreviewStale && !Find<Button>( dialog, "TransformApply" ).IsEnabled && ChangeRows( dialog ).Length == 0,
                "A changed chapter separator left the earlier preview to store" );
            CheckReviewCanceled( studio, dialog, command, baseline );
            Check( studio.PrintSettings.Profile.Values.IsEmpty, "Cancel changed the print profile" );

            var ( unchanged, unchangedCommand ) = OpenViewDialog<StructureDetectionDialog>( studio, "print-detect-chapters" );
            RunTransformDryRun( unchanged );
            InvokeTextDialogButton( unchanged, AutomationText.StructureApply, unchangedCommand );
            Check( studio.GlobalStatus.Text == AutomationText.StructureSettingsUnchanged && studio.PrintSettings.Profile.Values.IsEmpty && !studio.PrintSettings.Undo.IsEnabled,
                "A review that changed no setting stored a step: " + studio.GlobalStatus.Text );
            studio.CloseTestSession();
        } );

        // Issue #453 (preserve canonical EPUB; output detection separate from canonical TOC changes): an invalid draft refuses the
        // preview with its reason and stays as written, and without a Revision both commands are unavailable, so the read-only
        // Original is never read as the book to print.
        Test( "The structure review refuses an invalid draft and needs a Revision",
            () =>
        {
            var studio = OpenStructureBooks();
            var ( _, dialog, _ ) = OpenReview<StructureDetectionDialog>( studio, "print-detect-chapters" );
            CheckInvalidDraftRefusesPreview( studio, dialog, "second.xhtml" ).Discard();
            studio.CloseTestSession();
            CheckReviewNeedsRevision( StructureBook(), "print-page-break-rules", "print-detect-chapters" );
        } );
    }

    /// <param name="crowded">Whether the second chapter also holds one more empty span than a document may match.</param>
    private StudioWindow OpenStructureBooks( bool crowded = false ) => OpenBooks( StructureBook(), StructureBook( crowded ) );

    /// <summary>The navigation book whose chapters hold Latin and Cyrillic headings, an image, a reading start, a scene break and a subheading.</summary>
    private Book StructureBook( bool crowded = false )
    {
        var book = NavigationBook();
        var spans = crowded ? "\n<p>" + string.Concat( Enumerable.Repeat( "<span/>", StructureDetection.MaximumMatchesPerDocument + 1 ) ) + "</p>" : "";
        Pump( book.ReplaceDocumentSourceAsync( "book.xhtml", TransformRuleSource( FirstStructureChapter ) ) );
        Pump( book.ReplaceDocumentSourceAsync( "second.xhtml", TransformRuleSource( SecondStructureChapter + spans ) ) );
        return book;
    }

    /// <summary>
    /// Enters chapters marked by a rule and a page break, scene breaks, a reading start, the first image left out and two contents
    /// levels, and previews them, as the structure review capture shows it.
    /// </summary>
    private static void EnterFixtureStructure( Window dialog )
    {
        Find<TextBox>( dialog, "StructureChapterXpath" ).Text = "//h1";
        Find<ComboBox>( dialog, "StructureChapterMark" ).SelectedIndex = ( int ) ChapterMark.Both;
        Find<TextBox>( dialog, "StructureBreakXpath" ).Text = "//hr";
        Find<TextBox>( dialog, "StructureStartXpath" ).Text = "//p[@class='start']";
        Find<CheckBox>( dialog, "StructureRemoveFirstImage" ).IsChecked = true;
        Find<TextBox>( dialog, "StructureLevelXpath3" ).Text = "";
        RunTransformDryRun( dialog );
    }

    private static ChapterMark? SelectedMark( Window dialog ) => Find<ComboBox>( dialog, "StructureChapterMark" ).SelectedIndex is >= 0 and var index ? ( ChapterMark ) index : null;

    /// <summary>Whether every field and list of the review has the name assistive technology reads.</summary>
    private static bool StructureFieldsNamed( Window dialog ) => dialog.GetVisualDescendants()
        .OfType<Control>()
        .Where( control => control is TextBox or ComboBox or CheckBox or ListBox && control.TemplatedParent is null )
        .All( control => !string.IsNullOrWhiteSpace( AutomationProperties.GetName( control ) ) );

    private static string ChapterRole( string output ) => UiText.Format( AutomationText.StructureRoleChapter, output );

    /// <summary>A match row as the review lists it, located at the first occurrence of <paramref name="tag"/> in the Revision's document.</summary>
    private static string StructureRow( StudioWindow studio, int number, string role, string path, string tag, string element, string fragment, string excerpt )
    {
        var ( line, column ) = StructureSourcePosition( studio, path, tag );
        return UiText.Format( AutomationText.StructureMatchRow, number, role, path, line, column, element, fragment, excerpt );
    }

    /// <summary>The line and column, from 1, of the first occurrence of <paramref name="tag"/> in the Revision's document.</summary>
    private static ( int Line, int Column ) StructureSourcePosition( StudioWindow studio, string path, string tag )
    {
        var source = studio.Session.Project.After!.GetDocumentSource( path );
        var offset = source.IndexOf( tag, StringComparison.Ordinal );
        var before = source[ .. offset ];
        return ( before.Count( character => character == '\n' ) + 1, offset - before.LastIndexOf( '\n' ) );
    }

    /// <summary>The settings a profile states, in the order the review stores them.</summary>
    private static string StructureStored( PrintProfile profile ) => string.Join( "; ",
        new[]
        {
            "chapterXpath", "chapterMark", "breakXpath", "startXpath", "removeFirstImage", "tocLevel3"
        }
            .Where( profile.Values.ContainsKey )
            .Select( key => key + "=" + profile.Values[ key ] ) );
}
