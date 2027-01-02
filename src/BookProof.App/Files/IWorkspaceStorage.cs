using Avalonia.Platform.Storage;
using Vipl.BookProof.Ribbon;

namespace Vipl.BookProof.App.Files;

/// <summary>Native file pickers and the project, EPUB and validation report writers behind file commands.</summary>
internal interface IWorkspaceStorage
{
    Task<string?> PickAsync( IStorageProvider storage, string title, string[] patterns );

    Task<ImageAsset> ReadImageAsync( string path, CancellationToken ct );

    Task<ImmutableArray<byte>> ReadResourceAsync( string path, CancellationToken ct );

    Task<string?> SavePathAsync( IStorageProvider storage, string name, string pattern );

    /// <summary>Reads again what an earlier session chose, where the path stands for a document of the system (#575).</summary>
    Task RefreshAsync( IStorageProvider storage, string path );

    /// <summary>Whether a save to the path still reaches the place that was chosen.</summary>
    bool CanWrite( string path );

    /// <summary>
    /// Whether file commands save to paths the application writes itself. Not so in the browser, where a save picker gives a file the
    /// browser stores or downloads and the application never sees a path.
    /// </summary>
    bool SavesToPaths { get; }

    /// <summary>The file a save picker gives for an EPUB copy where paths are not available; null when the reader cancels.</summary>
    Task<IPickedFile?> SaveEpubFileAsync( IStorageProvider storage, string name );

    Task SaveProjectAsync( ReviewProject project, string path );

    Task WriteRevisionAsync( Book revision, string path, IEnumerable<string?> protectedPaths );

    Task WriteRevisionBytesAsync( Book revision, string path, IEnumerable<string?> protectedPaths, Func<Task<byte[]>> export );

    Task WriteReportAsync( ValidationReportDocument report, string path, IEnumerable<string?> protectedPaths );

    Task WriteStyleLibraryAsync( IReadOnlyList<NamedStyle> styles, string path, IEnumerable<string?> protectedPaths );

    Task WriteReviewReportAsync( ComparisonReviewReport report, string path, IEnumerable<string?> protectedPaths );

    Task WriteBookDesignAsync( BookTheme design, BookDesignPalette? palette, string path, IEnumerable<string?> protectedPaths );

    Task WriteWorkspaceAsync( CustomWorkspace workspace, string path, IEnumerable<string?> protectedPaths );

    Task WriteAutomationPlanAsync( AutomationPlan plan, string path, IEnumerable<string?> protectedPaths );

    Task WriteAutomationReportAsync( AutomationRunReport report, string path, IEnumerable<string?> protectedPaths );

    Task WriteXhtmlAsync( string source, string path, IEnumerable<string?> protectedPaths );

    Task WriteTransformRulesAsync( string serialized, string path, IEnumerable<string?> protectedPaths );

    Task WritePrintProfileAsync( PrintProfile profile, string path, IEnumerable<string?> protectedPaths );

    Task WritePrintPdfAsync( ImmutableArray<byte> pdf, string path, IEnumerable<string?> protectedPaths );

    Task WritePrintReportAsync( string report, string path, IEnumerable<string?> protectedPaths );

    Task WritePrintDiagnosticsAsync( byte[] diagnostics, string path, IEnumerable<string?> protectedPaths );

    Task WriteProofingDictionaryAsync( string path, string language, IReadOnlyList<ProofingTerm> entries, IEnumerable<string?> protectedPaths );
}
