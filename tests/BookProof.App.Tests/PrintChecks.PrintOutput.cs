using System.IO.Compression;
using Vipl.BookProof.Core.Localization;
using Vipl.BookProof.PrintModel.Localization;

namespace Vipl.BookProof.App.Tests;

public sealed partial class PrintChecks
{
    // Issue #418 ("Use shared layout artifact, no independent pagination in PDF generator"; "Output preflight,
    // cancel/progress, atomic safe save, no source changes; output same page count/positions as preview") and issue #461
    // (preflight and the report of what could not be applied): Export PDF writes the very PDF the preview shows, for the
    // surface it shows, with the drafts the revision has; an output that cannot be written is refused and leaves the
    // destination; Preflight lists what the print holds and the report is the same list as text. Nothing changes the book.
    [ AvaloniaFact( DisplayName = "Export PDF writes the print the preview shows, with drafts, refuses what cannot be written, and Preflight reports the same print" ) ]
    public void PrintOutputChecks()
    {
        var studio = OpenPrintBook( 40 );
        var revision = Snapshot( studio.Session.Project.After! );
        foreach ( var id in new[] { "print-export-pdf", "print-preflight", "print-conversion-report" } )
        {
            Assert.True( studio.CommandUnavailable( id ) is null && studio.Commands[ id ].All( control => control.IsEnabled ), id + " is not available over an open revision" );
        }

        Execute( studio, "workspace-print" );
        var preview = studio.PrintPreview;
        Pump( studio.WhenIdleAsync() );
        var print = preview.Artifacts ?? throw new InvalidOperationException( "No print was shown: " + preview.Message );

        // Issue #470 (print preflight must never give a false pass): a render with pages can still lack a readable PDF.
        var profile = studio.PrintSettings.Profile;
        var absent = PrintPreflightReport.Create( print with
        {
            PagesPdf = []
        }, profile, PrintPreviewSurface.Pages );
        var unreadable = PrintPreflightReport.Create( print with
        {
            PagesPdf = [ .. "Invalid PDF"u8 ]
        }, profile, PrintPreviewSurface.Pages );
        Assert.True( !absent.CanWrite && absent.Items.Contains( new( PrintPreflightSeverity.Blocking, PrintModelText.ThePrintHasNothingToWrite ) ),
            "Preflight allowed export of a render with no PDF" );
        Assert.True( !unreadable.CanWrite && unreadable.Items.Contains( new( PrintPreflightSeverity.Blocking, PrintModelText.ThePrintPdfCannotBeReadBack ) ),
            "Preflight allowed export of a render whose PDF could not be read" );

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
            Assert.True( asked is { Pattern: "*.pdf" } && asked.Value.Name.EndsWith( ".pdf", StringComparison.Ordinal ) && File.ReadAllBytes( pdf ).SequenceEqual( print.PagesPdf )
                && PdfRasterizer.PageCount( written ) == print.PageCount && preview.Artifacts == print,
                $"Export PDF did not write the shown pages: asked {asked}, {new FileInfo( pdf ).Length} bytes" );
        }

        Assert.True( studio.GlobalStatus.Text!.Contains( UiText.Format( PrintSetupText.PrintPdfExportedPages, print.PageCount, "print-output.pdf" ), StringComparison.Ordinal ), "The status does not name the written PDF: " + studio.GlobalStatus.Text );

        // A draft is part of the print: the export waits for the print of the draft and writes that one; the draft stays a draft.
        var buffer = ReviseDraft( studio, "First 1:", "Drafted 1:" );
        Execute( studio, "workspace-print" );
        Pump( studio.ExportPrintPdfToAsync( pdf ) );
        var drafted = preview.Artifacts!;
        Assert.True( drafted != print && !preview.Stale && File.ReadAllBytes( pdf ).SequenceEqual( drafted.PagesPdf ) && buffer.Modified && buffer.Draft.Contains( "Drafted 1:", StringComparison.Ordinal ),
            "The export did not write the print of the draft, or the draft did not stay" );

        // Refusals leave the destination: a foreign extension, a file the project reads, and sheets that cannot be imposed.
        var kept = File.ReadAllBytes( pdf );
        var foreign = Path.Combine( TempDirectory, "print-output.epub" );
        File.Delete( foreign );
        Pump( studio.ExportPrintPdfToAsync( foreign ) );
        Assert.True( !File.Exists( foreign ) && studio.GlobalStatus.Text == UiText.Format( PrintSetupText.PrintPdfNotExported, PrintModelText.ChoosePrintPdfDestination ),
            "A destination that is not a PDF was written or not explained: " + studio.GlobalStatus.Text );
        StatePrint( studio, ( "imposition", PrintSettingValue.Of( "booklet" ) ), ( "duplex", PrintSettingValue.Of( "off" ) ) );
        Execute( studio, "print-view-sheet" );
        Pump( studio.ExportPrintPdfToAsync( pdf ) );
        var unfolded = preview.Artifacts!;
        Assert.True( !unfolded.Sheets.Problems.IsEmpty && unfolded.SheetsPdf.IsEmpty && File.ReadAllBytes( pdf ).SequenceEqual( kept )
            // Issue #591 (review the unimposable-sheet message): the refusal states the sizes of that same print, so the
            // problem text is taken from the print rather than from its plan alone, as f9d4f884 (#418) did.
            && studio.GlobalStatus.Text == UiText.Format( PrintSetupText.PrintPdfNotExported, PrintProblemText.Of( unfolded ) ),
            "Sheets that cannot be imposed were exported, or the refusal replaced the earlier file: " + studio.GlobalStatus.Text );

        // Preflight reports that same print: blocking for the sheets it shows, a note once the pages are shown again.
        PrintPreflightReport? shown = null;
        studio.DialogAnswers.PrintPreflight = report =>
        {
            shown = report;
            return Task.FromResult( new PrintPreflightChoice( PrintPreflightAction.Close ) );
        };
        Execute( studio, "print-preflight" );
        Assert.True( shown is { CanWrite: false, Surface: PrintPreviewSurface.Sheets } && shown.Print == unfolded && shown.Items.Any( item => item.Severity == PrintPreflightSeverity.Blocking ),
            "Preflight of sheets that cannot be imposed does not block the output" );
        Execute( studio, "print-view-logical" );
        var report = Path.Combine( TempDirectory, "print-report.txt" );
        File.Delete( report );
        Pump( studio.ExportPrintReportToAsync( report ) );
        var text = File.ReadAllText( report );
        var pages = PrintPreflightReport.Create( unfolded, studio.PrintSettings.Profile, PrintPreviewSurface.Pages );
        Assert.True( pages.CanWrite && pages.Items.All( item => item.Severity != PrintPreflightSeverity.Blocking ) && pages.Items.Any( item => item.Severity == PrintPreflightSeverity.Note )
            && text == pages.ToText() && text.Contains( pages.Summary, StringComparison.Ordinal ) && pages.Lines.All( line => text.Contains( line, StringComparison.Ordinal ) )
            && studio.GlobalStatus.Text == UiText.Format( PrintSetupText.PrintReportExported, "print-report.txt" ),
            "The report is not the preflight of the pages as text: " + text );

        // The native dialog lists the same lines and can ask for the report.
        // #700 preserves the native #461 check (f9d4f884) through the same window adapter as production.
        using var dialog = new DialogViewWindow( new PrintPreflightDialog( pages ) );
        dialog.Show( studio );
        dialog.UpdateLayout();
        var list = dialog.GetVisualDescendants().OfType<ListBox>().Single();
        Assert.True( list.ItemCount == pages.Lines.Count() && dialog.GetVisualDescendants().OfType<TextBlock>().Any( block => block.Text == pages.Summary )
            && dialog.GetVisualDescendants().OfType<Button>().Select( button => button.Content as string ).Intersect( [ ControlsText.CloseDialog, PrintSetupText.PrintPreflightSaveReport ] ).Count() == 2
            && ControlsText.CloseDialog.IndexOf( '{' ) < 0,
            "The preflight dialog does not list the report with its summary and actions" );
        SaveCapture( dialog, "print-preflight-dialog.png" );
        dialog.Close();

        Assert.True( Preserved( studio.Session.Project.After!, revision ) && buffer.Modified && !studio.Session.CanUndo, "Print output changed the book, the draft or the history" );
    }

    // Issue #418 ("native print dialog or device capabilities", "UI screenshots"): Print asks for a printer in a dialog of the application that
    // names the print, starts from the profile and says what the printer would do differently. The request comes from the production command, and
    // the dialog is shown over printers that answer without a device, so that the picture is the same on every computer.
    [ AvaloniaFact( DisplayName = "Print opens the print dialog over the print the preview shows, and closing it prints nothing" ) ]
    public void PrintDialogOpens()
    {
        var studio = OpenPrintBook( 12 );
        Execute( studio, "workspace-print" );
        StatePrint( studio, ( "copies", PrintSettingValue.Of( 2m ) ) );
        Pump( studio.WhenIdleAsync() );
        var revision = Snapshot( studio.Session.Project.After! );
        PrintJobRequest? asked = null;
        studio.DialogAnswers.PrintJob = request =>
        {
            asked = request;
            return Task.FromResult<PrintJobChoice?>( null );
        };
        Execute( studio, "print-document" );
        Pump( studio.WhenIdleAsync() );
        Assert.NotNull( asked );
        Assert.Equal( ( studio.PrintPreview.Artifacts, studio.Session.Project.After!.Name ), ( asked.Report.Print, asked.Title ) );
        Assert.Equal( PrinterMediaSize.Of( 148_000, 210_000 ), asked.PageSize );

        SamplePrinters printers = new();
        using var dialog = new DialogViewWindow( new PrintJobDialog( asked with
        {
            Printers = printers,
            Installed = [ new( "office", "Office laser", IsDefault: true ), new( "labels", "Label printer" ) ]
        } ) );
        dialog.Show( studio );
        Dispatcher.UIThread.RunJobs();
        dialog.UpdateLayout();
        Assert.Equal( 2m, dialog.GetVisualDescendants().OfType<NumericUpDown>().Single().Value );
        Assert.Single( dialog.GetVisualDescendants().OfType<Button>(), button => button is { IsDefault: true, IsEffectivelyEnabled: true } );
        SaveCapture( dialog, "print-job-dialog.png" );
        dialog.Close();
        Assert.True( Preserved( studio.Session.Project.After!, revision ), "Asking for a printer changed the book" );
        studio.CloseTestSession();
    }

    /// <summary>Printers with ordinary office capabilities and no device behind them.</summary>
    private sealed class SamplePrinters : IPrinters
    {
        public PrinterAccess Access => PrinterAccess.Listed;

        public Task<ImmutableArray<Printer>> ListAsync( CancellationToken cancellationToken ) =>
            Task.FromResult<ImmutableArray<Printer>>( [ new( "office", "Office laser", IsDefault: true ), new( "labels", "Label printer" ) ] );

        public Task<PrinterCapabilities> CapabilitiesAsync( Printer printer, CancellationToken cancellationToken ) =>
            Task.FromResult( new PrinterCapabilities( [ new( "A4", PrinterMediaSize.Of( 210_000, 297_000 ), IsDefault: true ) ], AnyPaper: false, BothSides: true )
            {
                UnprintableEdge = 4_200
            } );

        public Task PrintAsync( PrintJob job, ImmutableArray<byte> pdf, CancellationToken cancellationToken ) => throw new InvalidOperationException();
    }

    // Issue #427 (acceptance audit of the print: "preview from the same prepared snapshot" and preflight without false
    // reports): the book's own @page rule states the paper while the profile does not (#415, #444), and the print is laid out
    // on it. The preflight compared the PDF with the paper of the profile alone, so it warned about the size of every such
    // print. It compares with the paper the print was asked for, and still warns where the file differs from that.
    [ AvaloniaFact( DisplayName = "A print on the paper the book's own page rule states is not reported as printed on another paper than asked for" ) ]
    public void PreflightKnowsPaperOfBook()
    {
        var ( studio, untouched ) = OpenPrintStyledBook( "@page { size: A4 landscape }" );
        Execute( studio, "workspace-print" );
        Pump( studio.WhenIdleAsync() );
        var print = studio.PrintPreview.Artifacts!;
        Assert.Equal( 297.0, print.PageWidthMicrometers / 1000.0, 0.1 );
        Assert.Equal( 210.0, print.PageHeightMicrometers / 1000.0, 0.1 );
        var differs = ErrorText.Format( PrintModelText.PrintPdfPageSizeDiffers, 1, ErrorText.Format( PrintModelText.PrintPdfBoxSize, 297.0, 210.0 ), 148.0, 210.0 );
        Assert.DoesNotContain( differs, Messages( print ) );
        Assert.Contains( differs,
            Messages( print with
            {
                Paper = PrintPageSizes.Trim( studio.PrintSettings.Profile )
            } ) );
        CloseUntouchedPrintBook( studio, untouched, "The preflight changed the book or its draft" );
        return;

        IEnumerable<string> Messages( PrintArtifacts artifacts ) => PrintPreflightReport.Create( artifacts, studio.PrintSettings.Profile, PrintPreviewSurface.Pages ).Items.Select( item => item.Message );
    }

    // Issue #470 (source and version guards in print preflight): a report prepared for an older profile cannot replace the
    // user's existing file; a change from pages to sheets also requires a retry without changing the revision. The print laid
    // out last serves the next output while nothing changed (#427), so a step that needs a layout under way states a new value first.
    [ AvaloniaFact( DisplayName = "Print preflight refuses a report when the profile or output surface changes" ) ]
    public void PrintOutputStaleChecks()
    {
        var studio = OpenPrintBook( 8 );
        var book = studio.Session.Project.After!;
        var bytes = Snapshot( book );
        var report = Path.Combine( TempDirectory, "print-stale-report.txt" );
        const string previous = "Previous print preflight report";
        RefusesAfter( () => StatePrint( studio, ( "paper", PrintSettingValue.Of( "A6" ) ) ),
            "Preflight accepted the report of the previous profile" );

        Pump( studio.ExportPrintReportToAsync( report ) );
        Assert.True( File.ReadAllText( report ) != previous && Preserved( book, bytes ) );

        StatePrint( studio, ( "blankLine", PrintSettingValue.Of( true ) ) );
        RefusesAfter( () => ChangeSurface( PrintPreviewSurface.Sheets ),
            "The report switched to sheets during layout and replaced the destination" );
        Pump( studio.ExportPrintReportToAsync( report ) );
        Assert.True( File.ReadAllLines( report ).Contains( PrintSetupText.PrintPreflightOutputSheets ), "Retry did not report on the selected sheets" );
        ChangeSurface( PrintPreviewSurface.Pages );

        studio.Files.SavePath = ( _, _ ) => throw new CheckFailedException( "Preflight asked for a destination after the profile changed" );
        studio.DialogAnswers.PrintPreflight = _ =>
        {
            StatePrint( studio, ( "paper", PrintSettingValue.Of( "A5" ) ) );
            return Task.FromResult( new PrintPreflightChoice( PrintPreflightAction.SaveReport ) );
        };
        Execute( studio, "print-preflight" );
        Assert.True( studio.GlobalStatus.Text == PrintSetupText.PrintOutputSourceChanged, "Preflight accepted a report after its dialog became stale" );

        var diagnostics = Path.Combine( TempDirectory, "print-stale-diagnostics.zip" );
        File.WriteAllText( diagnostics, previous );
        studio.DialogAnswers.PrintPreflight = _ => Task.FromResult( new PrintPreflightChoice( PrintPreflightAction.SaveDiagnostics, true ) );
        studio.Files.SavePath = ( _, _ ) =>
        {
            StatePrint( studio, ( "paper", PrintSettingValue.Of( "A6" ) ) );
            return Task.FromResult<string?>( diagnostics );
        };
        Execute( studio, "print-preflight" );
        Assert.True( File.ReadAllText( diagnostics ) == previous && studio.GlobalStatus.Text == PrintSetupText.PrintOutputSourceChanged && Preserved( book, bytes ),
            "Preflight replaced diagnostics after the profile changed while choosing the destination, or changed the book" );

        // Issue #470: the direct report and PDF commands also keep their original inputs through the destination picker.
        var pdf = Path.Combine( TempDirectory, "print-stale-output.pdf" );
        RefusesPickerChange( "print-export-pdf", pdf, () => ChangeSurface( PrintPreviewSurface.Sheets ) );
        RefusesPickerChange( "print-conversion-report", report, () => StatePrint( studio, ( "paper", PrintSettingValue.Of( "A5" ) ) ) );
        Assert.True( Preserved( book, bytes ), "Refusing stale exports changed the revision" );

        studio.CloseTestSession();
        return;

        void RefusesAfter( Action change, string failure )
        {
            File.WriteAllText( report, previous );
            var pending = studio.ExportPrintReportToAsync( report );
            Assert.True( !pending.IsCompleted && studio.GlobalStatus.Text == PrintSetupText.PrintOutputPreparing, "The report did not wait for background layout" );
            change();
            Pump( pending );
            Assert.True( File.ReadAllText( report ) == previous && studio.GlobalStatus.Text == PrintSetupText.PrintOutputSourceChanged, failure );
        }

        void RefusesPickerChange( string command, string destination, Action change )
        {
            File.WriteAllText( destination, previous );
            studio.Files.SavePath = ( _, _ ) =>
            {
                change();
                return Task.FromResult<string?>( destination );
            };
            Execute( studio, command );
            Assert.True( File.ReadAllText( destination ) == previous && studio.GlobalStatus.Text == PrintSetupText.PrintOutputSourceChanged,
                $"{command} replaced its destination after the print changed during the picker" );
        }

        void ChangeSurface( PrintPreviewSurface surface ) => studio.PrintPreview.Change( ( view, _ ) => view with
        {
            Surface = surface
        } );
    }

    // Issue #596 ("prepared tree/CSS/layout snapshots and downloadable diagnostics with no source-data leakage"; "Preflight
    // actual trim/media/bleed, resources/fonts and applied/unsupported settings"; "Test ... native controls/screenshots";
    // "tagged PDF ... actual tag recorder"): the preflight states what the written PDF holds, read back from it, including
    // the structure tree of a tagged print; the preflight dialog saves the diagnostics as a ZIP file that holds the stages
    // debugStages kept and none of the book's text unless the user ticks it; a foreign extension is refused; nothing changes the book.
    [ AvaloniaFact( DisplayName = "Print diagnostics from the preflight dialog keep the retained stages, leave the book's text out unless it is included, and the preflight reads the tagged PDF back" ) ]
    public void PrintDiagnosticsChecks()
    {
        var studio = OpenPrintBook( 6 );
        var revision = Snapshot( studio.Session.Project.After! );
        StatePrint( studio, ( "debugStages", PrintSettingValue.Of( true ) ), ( "pdfTagged", PrintSettingValue.Of( true ) ), ( "verbose", PrintSettingValue.Of( "detailed" ) ) );
        Execute( studio, "workspace-print" );
        Pump( studio.WhenIdleAsync() );
        var print = studio.PrintPreview.Artifacts ?? throw new InvalidOperationException( "No print was shown: " + studio.PrintPreview.Message );
        Assert.True( print.Stages is { Layout.Length: > 0 } stages && stages.Layout.Length == print.PageCount && !print.FindingRecords.IsDefault, "The print did not keep the stages debugStages asks for" );

        // The save dialog answers only when it is asked for a ZIP file named for the diagnostics.
        var zip = Path.Combine( TempDirectory, "print-diagnostics.zip" );
        File.Delete( zip );
        studio.Files.SavePath = ( name, pattern ) => Task.FromResult( name == FilePatterns.PrintDiagnosticsFileName && pattern == "*.zip" ? zip : null );
        PrintPreflightReport? shown = null;
        var includesBookText = false;
        studio.DialogAnswers.PrintPreflight = report =>
        {
            shown = report;
            return Task.FromResult( new PrintPreflightChoice( PrintPreflightAction.SaveDiagnostics, includesBookText ) );
        };
        Execute( studio, "print-preflight" );
        var redacted = Entries( zip );
        Assert.True( File.Exists( zip ) && shown is { Inspection.Structure.HasStructureTree: true, CanWrite: true } && shown.Print == print
               && File.ReadAllBytes( zip ).SequenceEqual( shown.Diagnostics( false ) ) && redacted.ContainsKey( "stages/prepared.xhtml" ) && redacted.ContainsKey( "inspection.txt" )
               && !redacted.Values.Any( text => text.Contains( "quick brown fox", StringComparison.Ordinal ) || text.Contains( "First 1", StringComparison.Ordinal ) )
               && shown.Checks.Any( check => check.Message.StartsWith( PrintModelText.PrintPdfTagged[ .. 12 ], StringComparison.Ordinal ) )
               && shown.Items.Any( item => item.Severity == PrintPreflightSeverity.Note
                                           && item.Message == ErrorText.Format( PrintSetupText.PrintPdfSettingsApplied, "pdfTagged, debugStages, verbose" ) )
               && shown.Lines.Count() == shown.Items.Length && studio.GlobalStatus.Text == UiText.Format( PrintSetupText.PrintDiagnosticsExported, "print-diagnostics.zip" ),
            "The diagnostics were not saved without the book's text from the preflight of the tagged print: " + studio.GlobalStatus.Text );

        includesBookText = true;
        Execute( studio, "print-preflight" );
        Assert.True( Entries( zip ).Values.Any( text => text.Contains( "quick brown fox", StringComparison.Ordinal ) ), "The diagnostics did not include the book's text the user asked for" );

        var foreign = Path.Combine( TempDirectory, "print-diagnostics.txt" );
        File.Delete( foreign );
        Pump( studio.ExportPrintDiagnosticsToAsync( foreign, false ) );
        Assert.True( !File.Exists( foreign ) && studio.GlobalStatus.Text == UiText.Format( PrintSetupText.PrintDiagnosticsNotExported, PrintModelText.ChoosePrintDiagnosticsDestination ),
            "Diagnostics were written under a foreign extension or not explained: " + studio.GlobalStatus.Text );

        // The native dialog leaves the book's text out until the user ticks it, and closes with that choice.
        // #700 preserves the #596 opt-in check (99ffc418) on the hosted dialog, including its result.
        using var dialog = new DialogViewWindow( new PrintPreflightDialog( shown! ) );
        var closing = dialog.ShowDialog<PrintPreflightChoice?>( studio );
        Dispatcher.UIThread.RunJobs();
        var bookText = Find<CheckBox>( dialog, "PrintPreflightIncludeBookText" );
        Assert.True( bookText.IsChecked == false && Equals( bookText.Content, PrintSetupText.PrintPreflightIncludeBookText ), "The dialog includes the book's text before the user asks" );
        bookText.IsChecked = true;
        SaveCapture( dialog, "print-preflight-diagnostics.png" );
        Find<Button>( dialog, "PrintPreflightSaveDiagnostics" ).RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
        WaitForUi( () => closing.IsCompleted );
        Assert.True( closing.Result == new PrintPreflightChoice( PrintPreflightAction.SaveDiagnostics, true ), "The dialog did not close with the diagnostics and the user's choice: " + closing.Result );

        Assert.True( Preserved( studio.Session.Project.After!, revision ), "Print diagnostics changed the book" );
        studio.CloseTestSession();
        return;

        static Dictionary<string, string> Entries( string path )
        {
            using var archive = ZipFile.OpenRead( path );
            return archive.Entries.ToDictionary( entry => entry.FullName, entry =>
            {
                using var reader = new StreamReader( entry.Open() );
                return reader.ReadToEnd();
            } );
        }
    }
}
