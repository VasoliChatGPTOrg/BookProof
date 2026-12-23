namespace Vipl.BookProof.PrintSetup;

public enum PrintProfileInput
{
    Profile,
    Cover,

    /// <summary>A package document (OPF) whose metadata the profile takes once (#701).</summary>
    Metadata
}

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

    /// <summary>The message the status line shows now, whoever reported it.</summary>
    string? Status { get; }

    string? RevisionUnavailable();

    void ViewChanged();

    void Report( string message );

    Task<PrintArtifacts> RenderAsync( BookSnapshot snapshot, PrintProfile profile, CancellationToken cancellationToken );

    /// <summary>The PDF of a part of a print (#418), taken out of the print as it is.</summary>
    Task<ImmutableArray<byte>> TakeAsync( PrintArtifacts print, PrintOutputPart part, CancellationToken cancellationToken );

    Task<PrintPreflightChoice> ReviewAsync( PrintPreflightReport report );

    /// <summary>Shows what preparing a print changed in the book (#427); null when it is closed without going on beside the pages.</summary>
    Task<PrintChangesChoice?> InspectChangesAsync( PrintArtifacts print );

    /// <summary>Opens the workspace that has the preview, where another one is open.</summary>
    Task ShowPreviewAsync();

    /// <summary>Opens a block of the Revision at its start tag.</summary>
    void OpenSource( PrintPreparedBlock block );

    /// <summary>Shows the paper catalog; null when it is cancelled.</summary>
    Task<PaperChoice?> ChoosePaperAsync( PaperCatalogRequest request );

    Task<string?> PickProfileInputAsync( PrintProfileInput input );

    Task<ImmutableArray<byte>> ReadProfileInputAsync( PrintProfileInput input, string path );

    Task<string?> SaveProfilePathAsync( string profileName );

    Task WriteProfileAsync( PrintProfile profile, string path );

    Task<string?> SavePathAsync( PrintDestination destination );

    Task WritePdfAsync( ImmutableArray<byte> pdf, string path );

    Task WriteReportAsync( string report, string path );

    Task WriteDiagnosticsAsync( byte[] diagnostics, string path );
}
