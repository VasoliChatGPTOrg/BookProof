using Vipl.BookProof.App.Dialogs.Output;
using Vipl.BookProof.App.Print;

namespace Vipl.BookProof.App.Tests;

internal sealed partial class GuiSuite
{
    // Issue #418 ("Use shared layout artifact, no independent pagination in PDF generator"; "Output preflight,
    // cancel/progress, atomic safe save, no source changes; output same page count/positions as preview") and issue #461
    // (preflight and the report of what could not be applied): Export PDF writes the very PDF the preview shows, for the
    // surface it shows, with the drafts the revision has; an output that cannot be written is refused and leaves the
    // destination; Preflight lists what the print holds and the report is the same list as text. Nothing changes the book.
    private void PrintOutputChecks() => Test( "Export PDF writes the print the preview shows, with drafts, refuses what cannot be written, and Preflight reports the same print",
        () =>
    {
        var studio = OpenPrintBook( 40 );
        var revision = Snapshot( studio.Session.Project.After! );
        foreach ( var id in new[] { "print-export-pdf", "print-preflight", "print-conversion-report" } )
        {
            Check( studio.CommandUnavailable( id ) is null && studio.Commands[ id ].All( control => control.IsEnabled ), id + " is not available over an open revision" );
        }

        Execute( studio, "workspace-print" );
        var preview = studio.PrintPreview;
        Pump( () => studio.PrintPreviewTask );
        var print = preview.Artifacts ?? throw new InvalidOperationException( "No print was shown: " + preview.Message );

        // The command asks for a PDF named after the book and writes the shown pages, byte for byte.
        var pdf = Path.Combine( TempDirectory, "print-output.pdf" );
        File.Delete( pdf );
        ( string Name, string Pattern )? asked = null;
        studio.Files.SavePath = ( name, pattern ) =>
        {
            asked = ( name, pattern );
            return Task.FromResult<string?>( pdf );
        };
        Execute( studio, "print-export-pdf" );
        using ( var written = File.OpenRead( pdf ) )
        {
            Check( asked is { Pattern: "*.pdf" } && asked.Value.Name.EndsWith( ".pdf", StringComparison.Ordinal ) && File.ReadAllBytes( pdf ).SequenceEqual( print.PagesPdf )
                && PdfRasterizer.PageCount( written ) == print.PageCount && preview.Artifacts == print,
                $"Export PDF did not write the shown pages: asked {asked}, {new FileInfo( pdf ).Length} bytes" );
        }

        Check( studio.GlobalStatus.Text!.Contains( UiText.Format( UiText.PrintPdfExportedPages, print.PageCount, "print-output.pdf" ), StringComparison.Ordinal ), "The status does not name the written PDF: " + studio.GlobalStatus.Text );

        // A draft is part of the print: the export waits for the print of the draft and writes that one; the draft stays a draft.
        var buffer = ReviseDraft( studio, "First 1:", "Drafted 1:" );
        Execute( studio, "workspace-print" );
        Pump( studio.ExportPrintPdfToAsync( pdf ) );
        var drafted = preview.Artifacts!;
        Check( drafted != print && !preview.Stale && File.ReadAllBytes( pdf ).SequenceEqual( drafted.PagesPdf ) && buffer.Modified && buffer.Draft.Contains( "Drafted 1:", StringComparison.Ordinal ),
            "The export did not write the print of the draft, or the draft did not stay" );

        // Refusals leave the destination: a foreign extension, a file the project reads, and sheets that cannot be imposed.
        var kept = File.ReadAllBytes( pdf );
        var foreign = Path.Combine( TempDirectory, "print-output.epub" );
        File.Delete( foreign );
        Pump( studio.ExportPrintPdfToAsync( foreign ) );
        Check( !File.Exists( foreign ) && studio.GlobalStatus.Text == UiText.Format( UiText.PrintPdfNotExported, Core.Localization.ErrorText.ChoosePrintPdfDestination ),
            "A destination that is not a PDF was written or not explained: " + studio.GlobalStatus.Text );
        StatePrint( studio, ( "imposition", PrintSettingValue.Of( "booklet" ) ), ( "duplex", PrintSettingValue.Of( "off" ) ) );
        Execute( studio, "print-view-sheet" );
        Pump( studio.ExportPrintPdfToAsync( pdf ) );
        var unfolded = preview.Artifacts!;
        Check( !unfolded.Sheets.Problems.IsEmpty && unfolded.SheetsPdf.IsEmpty && File.ReadAllBytes( pdf ).SequenceEqual( kept )
            // Issue #591 (review the unimposable-sheet message): the refusal states the sizes of that same print, so the
            // problem text is taken from the print rather than from its plan alone, as f9d4f884 (#418) did.
            && studio.GlobalStatus.Text == UiText.Format( UiText.PrintPdfNotExported, PrintProblemText.Of( unfolded ) ),
            "Sheets that cannot be imposed were exported, or the refusal replaced the earlier file: " + studio.GlobalStatus.Text );

        // Preflight reports that same print: blocking for the sheets it shows, a note once the pages are shown again.
        PrintPreflightReport? shown = null;
        studio.DialogAnswers.PrintPreflight = report =>
        {
            shown = report;
            return Task.FromResult( false );
        };
        Execute( studio, "print-preflight" );
        Check( shown is { CanWrite: false, Surface: PrintPreviewSurface.Sheets } && shown.Print == unfolded && shown.Items.Any( item => item.Severity == PrintPreflightSeverity.Blocking ),
            "Preflight of sheets that cannot be imposed does not block the output" );
        Execute( studio, "print-view-logical" );
        var report = Path.Combine( TempDirectory, "print-report.txt" );
        File.Delete( report );
        Pump( studio.ExportPrintReportToAsync( report ) );
        var text = File.ReadAllText( report );
        var pages = PrintPreflightReport.Create( unfolded, studio.PrintSettings.Profile, PrintPreviewSurface.Pages );
        Check( pages.CanWrite && pages.Items.All( item => item.Severity != PrintPreflightSeverity.Blocking ) && pages.Items.Any( item => item.Severity == PrintPreflightSeverity.Note )
            && text == pages.ToText() && text.Contains( pages.Summary, StringComparison.Ordinal ) && pages.Lines.All( line => text.Contains( line, StringComparison.Ordinal ) )
            && studio.GlobalStatus.Text == UiText.Format( UiText.PrintReportExported, "print-report.txt" ),
            "The report is not the preflight of the pages as text: " + text );

        // The native dialog lists the same lines and can ask for the report.
        var dialog = new PrintPreflightDialog( pages );
        dialog.Show( studio );
        dialog.UpdateLayout();
        var list = dialog.GetVisualDescendants().OfType<ListBox>().Single();
        Check( list.ItemCount == pages.Lines.Count() && dialog.GetVisualDescendants().OfType<TextBlock>().Any( block => block.Text == pages.Summary )
            && dialog.GetVisualDescendants().OfType<Button>().Select( button => button.Content as string ).Intersect( [ UiText.CloseDialog, UiText.PrintPreflightSaveReport ] ).Count() == 2
            && UiText.CloseDialog.IndexOf( '{' ) < 0,
            "The preflight dialog does not list the report with its summary and actions" );
        SaveCapture( dialog, "print-preflight-dialog.png" );
        dialog.Close();

        Check( Preserved( studio.Session.Project.After!, revision ) && buffer.Modified && !studio.Session.CanUndo, "Print output changed the book, the draft or the history" );
        studio.CloseTestSession();
    } );
}
