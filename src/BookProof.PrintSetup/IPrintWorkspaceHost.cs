namespace Vipl.BookProof.PrintSetup;

public enum PrintDestination
{
    Pdf,
    Report,
    Diagnostics
}

/// <summary>Live project, rendering capabilities and protected output destinations supplied by the platform.</summary>
public interface IPrintWorkspaceHost
{
    EditingSession Session { get; }
    PrintSettingsPanel Settings { get; }
    PrintPreviewOptions Options { get; }
    bool PreviewOffered { get; }
    bool IsSupported { get; }
    bool Closed { get; }

    string? RevisionUnavailable();
    void ViewChanged();
    void Report( string message );
    Task<PrintArtifacts> RenderAsync( BookSnapshot snapshot, PrintProfile profile, CancellationToken cancellationToken );
    Task<PrintPreflightChoice> ReviewAsync( PrintPreflightReport report );
    Task<string?> SavePathAsync( PrintDestination destination );
    Task WritePdfAsync( ImmutableArray<byte> pdf, string path );
    Task WriteReportAsync( string report, string path );
    Task WriteDiagnosticsAsync( byte[] diagnostics, string path );
}
