using System.Diagnostics;
using System.Text;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    internal Task ExportPrintPdfToAsync( string path ) => Printing.ExportPrintPdfToAsync( path );

    internal Task ExportPrintReportToAsync( string path ) => Printing.ExportPrintReportToAsync( path );

    internal Task ExportPrintDiagnosticsToAsync( string path, bool includesBookText ) => Printing.ExportPrintDiagnosticsToAsync( path, includesBookText );

    private sealed class PrintHost( StudioWindow window ) : FeatureHost( window ), IPrintWorkspaceHost
    {
        public PrintSettingsPanel Settings => Window.PrintSettings;

        public PrintPreviewOptions Options => Window.Options.Print;

        public bool PreviewOffered => Window.PrintPreviewOffered;

        public bool IsSupported => PrintEngine.IsSupported;

        public string? Status => Window.GlobalStatus.Text;

        public string? RevisionUnavailable() => Window.RevisionUnavailable();

        public void ViewChanged()
        {
            Window.ShowPrintPreviewState();
            if ( Window.PreviewOnly )
            {
                Window.UpdateZoomStatus();
            }
        }

        public Task<PrintArtifacts> RenderAsync( BookSnapshot snapshot, PrintProfile profile, CancellationToken cancellationToken ) =>
            PrintEngine.RenderAsync( snapshot, profile, cancellationToken );

        public Task<ImmutableArray<byte>> TakeAsync( PrintArtifacts print, PrintOutputPart part, CancellationToken cancellationToken ) =>
            PrintEngine.TakeAsync( print, part, cancellationToken );

        public IPrinters Printers => Window._runtime.Printers;

        public Task<PrintJobChoice?> ChoosePrinterAsync( PrintJobRequest request ) => Window.Dialogs.PrintJobAsync( Window, request );

        public IDisposable BeginWork( PrintWork work, string label, Action cancel ) =>
            Window.Work.Begin( work == PrintWork.Printing ? WorkKind.Printing : WorkKind.LayingOutPrint, label, cancel );

        public Task<PrintPreflightChoice> ReviewAsync( PrintPreflightReport report ) => Window.Dialogs.PrintPreflightAsync( Window, report );

        public Task<PrintChangesChoice?> InspectChangesAsync( PrintArtifacts print ) => Window.Dialogs.PrintChangesAsync( Window, print );

        public Task ShowPreviewAsync() => PreviewOffered ? Task.CompletedTask : Window.SwitchWorkspaceAsync( WorkspaceKind.Print );

        public void OpenSource( PrintPreparedBlock block ) => Window.Activity.Track( Window.OpenExplorerLocationAsync( new DocumentLocation( BookSide.Revision, block.Position.Path )
        {
            SourceOffset = block.SourceOffset
        } ) );

        public Task<PaperChoice?> ChoosePaperAsync( PaperCatalogRequest request ) => Window.Dialogs.PaperCatalogAsync( Window, request );

        public Task<string?> PickProfileInputAsync( PrintProfileInput input ) => input switch
        {
            PrintProfileInput.Cover => Window.PickLiveAsync( PrintSetupText.PrintProfileEmbedCover, [ .. ImageAsset.FilePatterns ] ),
            PrintProfileInput.Metadata => Window.PickLiveAsync( PrintSetupText.PrintProfileImportMetadata, [ FilePatterns.PackagePattern ] ),
            _ => Window.PickLiveAsync( PrintSetupText.PrintProfileImport, [ FilePatterns.PrintProfilePattern ] )
        };

        public async Task<ImmutableArray<byte>> ReadProfileInputAsync( PrintProfileInput input, string path ) => input == PrintProfileInput.Cover
            ? ( await Window.Storage.ReadImageAsync( path, CancellationToken.None ) ).Bytes
            : await Window.Storage.ReadResourceAsync( path, CancellationToken.None );

        public Task<string?> SaveProfilePathAsync( string profileName ) =>
            Window.SaveLivePathAsync( FilePatterns.PrintProfileFileName( profileName ), FilePatterns.PrintProfilePattern );

        public Task WriteProfileAsync( PrintProfile profile, string path ) =>
            Window.Storage.WritePrintProfileAsync( profile, path, Window.ProtectedFileInputs() );

        public Task<string?> SavePathAsync( PrintDestination destination ) => OperatingSystem.IsBrowser() ? BrowserPathAsync( destination ) : destination switch
        {
            PrintDestination.Pdf => Window.SaveLivePathAsync( FilePatterns.PrintPdfFileName( Session.Project.After?.Name ), FilePatterns.Pdf ),
            PrintDestination.Report => Window.SaveLivePathAsync( FilePatterns.PrintReportFileName, FilePatterns.PrintReportPattern ),
            PrintDestination.Diagnostics => Window.SaveLivePathAsync( FilePatterns.PrintDiagnosticsFileName, FilePatterns.PrintDiagnosticsPattern ),
            _ => throw new UnreachableException()
        };

        public Task WritePdfAsync( ImmutableArray<byte> pdf, string path ) => OperatingSystem.IsBrowser()
            ? Window.WriteBrowserPrintFileAsync( path, pdf.IsDefault ? ReadOnlyMemory<byte>.Empty : pdf.AsMemory() )
            : Window.Storage.WritePrintPdfAsync( pdf, path, Window.ProtectedFileInputs() );

        public Task WriteReportAsync( string report, string path ) => OperatingSystem.IsBrowser()
            ? Window.WriteBrowserPrintFileAsync( path, Encoding.UTF8.GetBytes( report ) )
            : Window.Storage.WritePrintReportAsync( report, path, Window.ProtectedFileInputs() );

        public Task WriteDiagnosticsAsync( byte[] diagnostics, string path ) => OperatingSystem.IsBrowser()
            ? Window.WriteBrowserPrintFileAsync( path, diagnostics )
            : Window.Storage.WritePrintDiagnosticsAsync( diagnostics, path, Window.ProtectedFileInputs() );

        /// <summary>Issue #567: the browser head chooses its print output with the browser's save picker, which gives no local path.</summary>
        private Task<string?> BrowserPathAsync( PrintDestination destination ) => destination switch
        {
            PrintDestination.Pdf => Window.ChooseBrowserPrintFileAsync( FilePatterns.PrintPdfFileName( Session.Project.After?.Name ), FilePatterns.Pdf, PrintSetupText.PrintCommandExportPdf ),
            PrintDestination.Report => Window.ChooseBrowserPrintFileAsync( FilePatterns.PrintReportFileName, FilePatterns.PrintReportPattern, PrintSetupText.PrintCommandPreflight ),
            PrintDestination.Diagnostics => Window.ChooseBrowserPrintFileAsync( FilePatterns.PrintDiagnosticsFileName, FilePatterns.PrintDiagnosticsPattern, PrintSetupText.PrintCommandDiagnostics ),
            _ => throw new UnreachableException()
        };
    }
}
