using Avalonia.Platform.Storage;
using Vipl.BookProof.Ribbon;

namespace Vipl.BookProof.App.Tests;

/// <summary>Replaces individual pickers and writers for one test window and uses the native storage for the rest.</summary>
internal sealed class ScriptedStorage : IWorkspaceStorage
{
    private readonly WorkspaceStorage _native = new();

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
        => Pick?.Invoke( title, patterns ) ?? _native.PickAsync( storage, title, patterns );

    public Task<ImageAsset> ReadImageAsync( string path, CancellationToken ct ) => _native.ReadImageAsync( path, ct );

    public Task<ImmutableArray<byte>> ReadResourceAsync( string path, CancellationToken ct ) => ReadResource?.Invoke( path, ct ) ?? _native.ReadResourceAsync( path, ct );

    public Task<string?> SavePathAsync( IStorageProvider storage, string name, string pattern )
        => SavePath?.Invoke( name, pattern ) ?? _native.SavePathAsync( storage, name, pattern );

    // #686 (reference export from the browser build): a test window given a save picker of its own saves as the browser does,
    // into the picker's file instead of a path; the picker answers with a file or with null for a cancelled save.
    internal Func<string, Task<IPickedFile?>>? SaveEpubFile { get; set; }

    public bool SavesToPaths => SaveEpubFile is null && _native.SavesToPaths;

    public Task<IPickedFile?> SaveEpubFileAsync( IStorageProvider storage, string name )
        => SaveEpubFile?.Invoke( name ) ?? _native.SaveEpubFileAsync( storage, name );

    public Task SaveProjectAsync( ReviewProject project, string path )
        => SaveProject?.Invoke( project, path ) ?? _native.SaveProjectAsync( project, path );

    // Since 016e03c1, without an issue, a scripted writer replaces the native one for a test window and the native one
    // writes otherwise. Issue #500 (TD-53): the choice is made before either writer runs, so exactly one of them receives
    // the protected paths and enumerates them.
    public Task WriteRevisionAsync( Book revision, string path, IEnumerable<string?> protectedPaths )
        => WriteRevision is { } write ? write( revision, path, protectedPaths ) : _native.WriteRevisionAsync( revision, path, protectedPaths );

    // #659, #608: inject an editor change after writing the reference copy but before reporting completion.
    internal Action? RevisionBytesWritten { get; set; }

    public async Task WriteRevisionBytesAsync( Book revision, string path, IEnumerable<string?> protectedPaths, Func<Task<byte[]>> export )
    {
        await _native.WriteRevisionBytesAsync( revision, path, protectedPaths, export );
        RevisionBytesWritten?.Invoke();
    }

    public Task WriteReportAsync( ValidationReportDocument report, string path, IEnumerable<string?> protectedPaths )
        => WriteReport is { } write ? write( report, path, protectedPaths ) : _native.WriteReportAsync( report, path, protectedPaths );

    public Task WriteStyleLibraryAsync( IReadOnlyList<NamedStyle> styles, string path, IEnumerable<string?> protectedPaths )
        => WriteStyleLibrary?.Invoke( styles, path ) ?? _native.WriteStyleLibraryAsync( styles, path, protectedPaths );

    public Task WriteWorkspaceAsync( CustomWorkspace workspace, string path, IEnumerable<string?> protectedPaths ) => _native.WriteWorkspaceAsync( workspace, path, protectedPaths );

    // #648 (2d15ab14). The writer may return after a second view has replaced the project plan.
    internal Action? AutomationPlanWritten { get; set; }

    public async Task WriteAutomationPlanAsync( AutomationPlan plan, string path, IEnumerable<string?> protectedPaths )
    {
        await _native.WriteAutomationPlanAsync( plan, path, protectedPaths );
        AutomationPlanWritten?.Invoke();
    }

    public Task WriteTransformRulesAsync( string serialized, string path, IEnumerable<string?> protectedPaths ) => _native.WriteTransformRulesAsync( serialized, path, protectedPaths );

    public Task WriteAutomationReportAsync( AutomationRunReport report, string path, IEnumerable<string?> protectedPaths ) => _native.WriteAutomationReportAsync( report, path, protectedPaths );

    public Task WritePrintProfileAsync( PrintProfile profile, string path, IEnumerable<string?> protectedPaths ) => _native.WritePrintProfileAsync( profile, path, protectedPaths );

    public Task WritePrintPdfAsync( ImmutableArray<byte> pdf, string path, IEnumerable<string?> protectedPaths ) => _native.WritePrintPdfAsync( pdf, path, protectedPaths );

    public Task WritePrintReportAsync( string report, string path, IEnumerable<string?> protectedPaths ) => _native.WritePrintReportAsync( report, path, protectedPaths );

    public Task WritePrintDiagnosticsAsync( byte[] diagnostics, string path, IEnumerable<string?> protectedPaths ) => _native.WritePrintDiagnosticsAsync( diagnostics, path, protectedPaths );

    public Task WriteReviewReportAsync( ComparisonReviewReport report, string path, IEnumerable<string?> protectedPaths ) => _native.WriteReviewReportAsync( report, path, protectedPaths );

    public Task WriteBookDesignAsync( BookTheme design, BookDesignPalette? palette, string path, IEnumerable<string?> protectedPaths )
        => _native.WriteBookDesignAsync( design, palette, path, protectedPaths );

    public Task WriteProofingDictionaryAsync( string path, string language, IReadOnlyList<ProofingTerm> entries, IEnumerable<string?> protectedPaths )
        => _native.WriteProofingDictionaryAsync( path, language, entries, protectedPaths );
}
