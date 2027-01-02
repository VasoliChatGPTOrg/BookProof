using Avalonia.Platform.Storage;
using Vipl.BookProof.Ribbon;

namespace Vipl.BookProof.App.Tests;

/// <summary>Replaces individual pickers and writers for one test window and uses the native storage for the rest.</summary>
internal sealed class ScriptedStorage : IWorkspaceStorage
{
    // #575: the working copies of picked documents, kept apart from those of the application.
    internal PickedDocuments Documents { get; set; } = new( Path.Combine( Path.GetTempPath(), "bookproof-documents-" + Guid.NewGuid() ) );

    private WorkspaceStorage Native => field ??= new( Documents );

    internal Func<string, string[], Task<string?>>? Pick { get; set; }

    // TD-80 (proposed in #527): lets a test hold a command workflow in its worker phase while it reads the chosen file.
    internal Func<string, CancellationToken, Task<ImmutableArray<byte>>>? ReadResource { get; set; }

    internal Func<string, string, Task<string?>>? SavePath { get; set; }
    internal Func<ReviewProject, string, Task>? SaveProject { get; set; }

    /// <summary>Every save of a project waits from now on until the returned source has its result.</summary>
    internal TaskCompletionSource HoldSaves()
    {
        TaskCompletionSource gate = new( TaskCreationOptions.RunContinuationsAsynchronously );
        SaveProject = async ( project, path ) =>
        {
            await gate.Task;
            await project.SaveAsync( path );
        };
        return gate;
    }

    internal Func<Book, string, IEnumerable<string?>, Task>? WriteRevision { get; set; }
    internal Func<ValidationReportDocument, string, IEnumerable<string?>, Task>? WriteReport { get; set; }

    internal Func<IReadOnlyList<NamedStyle>, string, Task>? WriteStyleLibrary { get; set; }

    public Task<string?> PickAsync( IStorageProvider storage, string title, string[] patterns )
        => Pick?.Invoke( title, patterns ) ?? Native.PickAsync( storage, title, patterns );

    public Task<ImageAsset> ReadImageAsync( string path, CancellationToken ct ) => Native.ReadImageAsync( path, ct );

    public Task<ImmutableArray<byte>> ReadResourceAsync( string path, CancellationToken ct ) => ReadResource?.Invoke( path, ct ) ?? Native.ReadResourceAsync( path, ct );

    public Task<string?> SavePathAsync( IStorageProvider storage, string name, string pattern )
        => SavePath?.Invoke( name, pattern ) ?? Native.SavePathAsync( storage, name, pattern );

    // #686 (reference export from the browser build): a test window given a save picker of its own saves as the browser does,
    // into the picker's file instead of a path; the picker answers with a file or with null for a cancelled save.
    internal Func<string, Task<IPickedFile?>>? SaveEpubFile { get; set; }

    public Task RefreshAsync( IStorageProvider storage, string path ) => Documents.RefreshAsync( path );

    public bool CanWrite( string path ) => Native.CanWrite( path );

    public bool SavesToPaths => SaveEpubFile is null && Native.SavesToPaths;

    public Task<IPickedFile?> SaveEpubFileAsync( IStorageProvider storage, string name )
        => SaveEpubFile?.Invoke( name ) ?? Native.SaveEpubFileAsync( storage, name );

    public Task SaveProjectAsync( ReviewProject project, string path )
        => SaveProject?.Invoke( project, path ) ?? Native.SaveProjectAsync( project, path );

    // Since 016e03c1, without an issue, a scripted writer replaces the native one for a test window and the native one
    // writes otherwise. Issue #500 (TD-53): the choice is made before either writer runs, so exactly one of them receives
    // the protected paths and enumerates them.
    public Task WriteRevisionAsync( Book revision, string path, IEnumerable<string?> protectedPaths )
        => WriteRevision is { } write ? write( revision, path, protectedPaths ) : Native.WriteRevisionAsync( revision, path, protectedPaths );

    // #659, #608: inject an editor change after writing the reference copy but before reporting completion.
    internal Action? RevisionBytesWritten { get; set; }

    public async Task WriteRevisionBytesAsync( Book revision, string path, IEnumerable<string?> protectedPaths, Func<Task<byte[]>> export )
    {
        await Native.WriteRevisionBytesAsync( revision, path, protectedPaths, export );
        RevisionBytesWritten?.Invoke();
    }

    public Task WriteReportAsync( ValidationReportDocument report, string path, IEnumerable<string?> protectedPaths )
        => WriteReport is { } write ? write( report, path, protectedPaths ) : Native.WriteReportAsync( report, path, protectedPaths );

    public Task WriteStyleLibraryAsync( IReadOnlyList<NamedStyle> styles, string path, IEnumerable<string?> protectedPaths )
        => WriteStyleLibrary?.Invoke( styles, path ) ?? Native.WriteStyleLibraryAsync( styles, path, protectedPaths );

    public Task WriteWorkspaceAsync( CustomWorkspace workspace, string path, IEnumerable<string?> protectedPaths ) => Native.WriteWorkspaceAsync( workspace, path, protectedPaths );

    // #648 (2d15ab14). The writer may return after a second view has replaced the project plan.
    internal Action? AutomationPlanWritten { get; set; }

    public async Task WriteAutomationPlanAsync( AutomationPlan plan, string path, IEnumerable<string?> protectedPaths )
    {
        await Native.WriteAutomationPlanAsync( plan, path, protectedPaths );
        AutomationPlanWritten?.Invoke();
    }

    public Task WriteXhtmlAsync( string source, string path, IEnumerable<string?> protectedPaths ) => Native.WriteXhtmlAsync( source, path, protectedPaths );

    public Task WriteTransformRulesAsync( string serialized, string path, IEnumerable<string?> protectedPaths ) => Native.WriteTransformRulesAsync( serialized, path, protectedPaths );

    public Task WriteAutomationReportAsync( AutomationRunReport report, string path, IEnumerable<string?> protectedPaths ) => Native.WriteAutomationReportAsync( report, path, protectedPaths );

    public Task WritePrintProfileAsync( PrintProfile profile, string path, IEnumerable<string?> protectedPaths ) => Native.WritePrintProfileAsync( profile, path, protectedPaths );

    public Task WritePrintPdfAsync( ImmutableArray<byte> pdf, string path, IEnumerable<string?> protectedPaths ) => Native.WritePrintPdfAsync( pdf, path, protectedPaths );

    public Task WritePrintReportAsync( string report, string path, IEnumerable<string?> protectedPaths ) => Native.WritePrintReportAsync( report, path, protectedPaths );

    public Task WritePrintDiagnosticsAsync( byte[] diagnostics, string path, IEnumerable<string?> protectedPaths ) => Native.WritePrintDiagnosticsAsync( diagnostics, path, protectedPaths );

    public Task WriteReviewReportAsync( ComparisonReviewReport report, string path, IEnumerable<string?> protectedPaths ) => Native.WriteReviewReportAsync( report, path, protectedPaths );

    public Task WriteBookDesignAsync( BookTheme design, BookDesignPalette? palette, string path, IEnumerable<string?> protectedPaths )
        => Native.WriteBookDesignAsync( design, palette, path, protectedPaths );

    public Task WriteProofingDictionaryAsync( string path, string language, IReadOnlyList<ProofingTerm> entries, IEnumerable<string?> protectedPaths )
        => Native.WriteProofingDictionaryAsync( path, language, entries, protectedPaths );
}
