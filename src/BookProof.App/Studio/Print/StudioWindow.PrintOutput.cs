using System.Diagnostics;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    internal Task ExportPrintPdfToAsync( string path ) => Printing.ExportPrintPdfToAsync( path );

    internal Task ExportPrintReportToAsync( string path ) => Printing.ExportPrintReportToAsync( path );

    internal Task ExportPrintDiagnosticsToAsync( string path, bool includesBookText ) => Printing.ExportPrintDiagnosticsToAsync( path, includesBookText );

    private sealed class PrintHost( StudioWindow window ) : IPrintWorkspaceHost
    {
        public EditingSession Session => window.Session;

        public PrintSettingsPanel Settings => window.PrintSettings;

        public PrintPreviewOptions Options => window.Options.Print;

        public bool PreviewOffered => window.PrintPreviewOffered;

        public bool IsSupported => PrintEngine.IsSupported;

        public bool Closed => window._closed;

        public string? RevisionUnavailable() => window.RevisionUnavailable();

        public void ViewChanged() => window.ShowPrintPreviewState();

        public void Report( string message ) => window.GlobalStatus.Text = message;

        public Task<PrintArtifacts> RenderAsync( BookSnapshot snapshot, PrintProfile profile, CancellationToken cancellationToken ) =>
            PrintEngine.RenderAsync( snapshot, profile, cancellationToken );

        public Task<PrintPreflightChoice> ReviewAsync( PrintPreflightReport report ) => window.Dialogs.PrintPreflightAsync( window, report );

        public Task<string?> PickProfileInputAsync( PrintProfileInput input ) => input == PrintProfileInput.Cover
            ? window.PickLiveAsync( PrintSetupText.PrintProfileEmbedCover, [ .. ImageAsset.FilePatterns ] )
            : window.PickLiveAsync( PrintSetupText.PrintProfileImport, [ FilePatterns.PrintProfilePattern ] );

        public async Task<ImmutableArray<byte>> ReadProfileInputAsync( PrintProfileInput input, string path ) => input == PrintProfileInput.Cover
            ? ( await window.Storage.ReadImageAsync( path, CancellationToken.None ) ).Bytes
            : await window.Storage.ReadResourceAsync( path, CancellationToken.None );

        public Task<string?> SaveProfilePathAsync( string profileName ) =>
            window.SaveLivePathAsync( FilePatterns.PrintProfileFileName( profileName ), FilePatterns.PrintProfilePattern );

        public Task WriteProfileAsync( PrintProfile profile, string path ) =>
            window.Storage.WritePrintProfileAsync( profile, path, window.ProtectedFileInputs() );

        public Task<string?> SavePathAsync( PrintDestination destination ) => destination switch
        {
            PrintDestination.Pdf => window.SaveLivePathAsync( FilePatterns.PrintPdfFileName( Session.Project.After?.Name ), FilePatterns.Pdf ),
            PrintDestination.Report => window.SaveLivePathAsync( FilePatterns.PrintReportFileName, FilePatterns.PrintReportPattern ),
            PrintDestination.Diagnostics => window.SaveLivePathAsync( FilePatterns.PrintDiagnosticsFileName, FilePatterns.PrintDiagnosticsPattern ),
            _ => throw new UnreachableException()
        };

        public Task WritePdfAsync( ImmutableArray<byte> pdf, string path ) => window.Storage.WritePrintPdfAsync( pdf, path, window.ProtectedFileInputs() );

        public Task WriteReportAsync( string report, string path ) => window.Storage.WritePrintReportAsync( report, path, window.ProtectedFileInputs() );

        public Task WriteDiagnosticsAsync( byte[] diagnostics, string path ) => window.Storage.WritePrintDiagnosticsAsync( diagnostics, path, window.ProtectedFileInputs() );
    }
}
