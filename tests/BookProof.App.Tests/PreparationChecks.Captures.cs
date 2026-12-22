using System.Runtime.CompilerServices;
using Avalonia.Automation;
using Avalonia.LogicalTree;
using Avalonia.Media.Imaging;
using PeachDrawing.PDF;
using Vipl.BookProof.Formatting.Localization;
using Vipl.BookProof.Print;
using Vipl.BookProof.Ribbon.Rendering;

namespace Vipl.BookProof.App.Tests;

public sealed partial class PreparationChecks
{
    // Issue #454 (actual screenshots per #399): the text transform rule editor is rendered in every application theme after a
    // dry run of ordered rules over Serbian Cyrillic and Latin text, with one change rejected and the selected change compared
    // in its source, so a person can review the rule list, the editor, the changes and the compare.
    internal void CaptureTransformRules( GuiCaptureReport report ) => CaptureReviewDialog<TransformRulesDialog>( report, OpenTransformBooks(), "print-add-rule", "transform-rules", DryRunCaptureRules, rejected: 3, selected: 4 );

    /// <summary>Enters three ordered rules over Serbian Cyrillic and Latin text and runs their dry run, as the rule editor capture shows it.</summary>
    private static void DryRunCaptureRules( Window dialog )
    {
        EnterTransformRule( dialog, "Crtice", "--", "—" );
        AddTransformRule( dialog, "Razmaci oko crte", @"\s—\s", "\u2009—\u2009", regex: true );
        AddTransformRule( dialog, "Navodnici", "„([^“]*)“", "«$1»", regex: true );
        RunTransformDryRun( dialog );
    }

    // Issue #451 (actual screenshots per #399): the text normalization review is rendered in every application theme after a
    // preview of Serbian Cyrillic to Latin, with one word rejected, the word split by markup compared and the foreign word listed as
    // left as written, so a person can review the options, the changes, the compare and the kept places.
    internal void CaptureTextNormalization( GuiCaptureReport report ) => CaptureReviewDialog<TextNormalizationDialog>( report, OpenNormalizationBooks(), "print-normalize-text", "text-normalization", PreviewCaptureNormalization, rejected: 1, selected: 2 );

    /// <summary>Previews Serbian Cyrillic to Latin over the normalization books, as the normalization review capture shows it.</summary>
    private static void PreviewCaptureNormalization( Window dialog )
    {
        Find<ComboBox>( dialog, "NormalizationKind" ).SelectedIndex = ( int ) TextNormalizationKind.CyrillicToLatin;
        RunTransformDryRun( dialog );
    }

    // Issue #452 (actual screenshots per #399): the OCR heuristics review is rendered in every application theme after a preview
    // of four rules over OCR damage in English and Serbian Cyrillic, with one join rejected and the heading proposal compared with
    // its evidence, so a person can review the rules, their tuning and findings, the proposals and the compare.
    internal void CaptureOcrHeuristics( GuiCaptureReport report ) => CaptureReviewDialog<OcrHeuristicsDialog>( report, OpenHeuristicBooks(), "print-heuristics", "ocr-heuristics", PreviewFixtureHeuristics, rejected: 2, selected: 3 );

    // Issue #453 (actual screenshots per #399): the structure detection review is rendered in every application theme after a
    // preview of chapters with a rule and page break, a scene break, the reading start, the first image and two contents levels
    // over Latin and Cyrillic headings, with the scene break shown in its source, so a person can review the settings, the
    // anchored matches and the source.
    internal void CaptureStructureReview( GuiCaptureReport report ) => CaptureReviewDialog<StructureDetectionDialog>( report, OpenStructureBooks(), "print-detect-chapters", "structure-detection", EnterFixtureStructure, rejected: null, selected: 4 );

    /// <summary>
    /// Renders a review dialog of the Print workspace in each application theme once <paramref name="preview"/> has run its
    /// preview, with one change rejected when the review decides changes and another selected for the compare, and closes the studio.
    /// </summary>
    private void CaptureReviewDialog<TDialog>( GuiCaptureReport report, StudioWindow studio, string command, string name, Action<Window> preview, int? rejected, int selected )
        where TDialog : DialogView
    {
        Execute( studio, "workspace-print" );
        foreach ( var ( theme, _ ) in ShowEachCaptureTheme( studio ) )
        {
            var ( dialog, operation ) = OpenViewDialog<TDialog>( studio, command );
            preview( dialog );
            var changes = Find<ListBox>( dialog, "TransformChanges" );
            if ( rejected is { } decided )
            {
                changes.SelectedIndex = decided;
                ClickNamed( dialog, "TransformReject" );
            }

            changes.SelectedIndex = selected;
            CaptureAndCancel( report, dialog, operation, name + "-" + theme, theme );
        }

        studio.CloseTestSession();
    }
}
