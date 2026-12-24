using System.Runtime.InteropServices;
using Avalonia.Platform.Storage;
using Vipl.BookProof.Ribbon;

namespace Vipl.BookProof.App.Files;

/// <summary>Uses the window's native storage provider for paths and the Core writers for atomic output.</summary>
internal sealed class WorkspaceStorage : IWorkspaceStorage
{
    public async Task<ImageAsset> ReadImageAsync( string path, CancellationToken ct )
    {
        var bytes = await ReadWithinLimitAsync( path, RichContentText.ImageExceedsResourceLimit, ct );
        return ImageAsset.Create( path, bytes.AsSpan() );
    }

    public Task<ImmutableArray<byte>> ReadResourceAsync( string path, CancellationToken ct ) => ReadWithinLimitAsync( path, EpubStructureErrors.TheReplacementExceedsTheResourceLimit, ct );

    /// <summary>Reads a file within the resource limit off the UI thread; bytes that are an image must also decode.</summary>
    private static Task<ImmutableArray<byte>> ReadWithinLimitAsync( string path, string tooLarge, CancellationToken ct ) => Task.Run( async () =>
    {
        if ( new FileInfo( path ).Length > Book.MaximumResourceBytes )
        {
            throw new InvalidDataException( tooLarge );
        }

        var bytes = ImmutableCollectionsMarshal.AsImmutableArray( await File.ReadAllBytesAsync( path, ct ).ConfigureAwait( false ) );
        if ( BinaryFormat.ImageExtension( bytes.AsSpan() ) is not null )
        {
            using var image = DisplayImage.Decode( bytes ) ?? throw new InvalidDataException( UiText.TheImageCannotBeDecoded );
        }

        ct.ThrowIfCancellationRequested();
        return bytes;
    },
        ct );

    public async Task<string?> PickAsync( IStorageProvider storage, string title, string[] patterns )
    {
        var picked = await storage.OpenFilePickerAsync( new FilePickerOpenOptions
        {
            Title = title,
            AllowMultiple = false,
            FileTypeFilter = [ new( title )
            {
                Patterns = patterns
            } ]
        } );
        return picked is [ var file, .. ] ? file.TryGetLocalPath() : null;
    }

    public async Task<string?> SavePathAsync( IStorageProvider storage, string name, string pattern )
    {
        var picked = await storage.SaveFilePickerAsync( SaveOptions( name, pattern ) );
        return picked?.TryGetLocalPath() is { } path ? FilePatterns.WithExtension( path, pattern, File.Exists ) : null;
    }

    /// <summary>The save dialog for a path. A dialog without a title of its own shows the name of the running program on Linux.</summary>
    internal static FilePickerSaveOptions SaveOptions( string name, string pattern ) => new()
    {
        Title = UiText.SaveFileTitle,
        SuggestedFileName = name,
        DefaultExtension = FilePatterns.Extension( pattern ).TrimStart( '.' ),
        ShowOverwritePrompt = true,
        FileTypeChoices = [ new( pattern )
        {
            Patterns = [ pattern ]
        } ]
    };

    public bool SavesToPaths => !OperatingSystem.IsBrowser();

    public async Task<IPickedFile?> SaveEpubFileAsync( IStorageProvider storage, string name )
    {
        var picked = await storage.SaveFilePickerAsync( new FilePickerSaveOptions
        {
            Title = ControlsText.ExportEPUB,
            SuggestedFileName = name,
            DefaultExtension = EpubFormat.Extension.TrimStart( '.' ),
            ShowOverwritePrompt = true,
            FileTypeChoices = [ new( ControlsText.ExportEPUB )
            {
                Patterns = [ FilePatterns.Epub ], MimeTypes = [ EpubFormat.MimeType ]
            } ]
        } );
        return picked is null ? null : new PickedStorageFile( picked );
    }

    private sealed class PickedStorageFile( IStorageFile file ) : IPickedFile
    {
        public string Name => file.Name;

        public Task<Stream> OpenWriteAsync() => file.OpenWriteAsync();

        public void Dispose() => file.Dispose();
    }

    public Task SaveProjectAsync( ReviewProject project, string path ) => project.SaveAsync( path );

    public Task WriteRevisionAsync( Book revision, string path, IEnumerable<string?> protectedPaths ) => EpubExport.WriteCopyAsync( revision, path, protectedPaths );

    public Task WriteRevisionBytesAsync( Book revision, string path, IEnumerable<string?> protectedPaths, Func<Task<byte[]>> export ) =>
        EpubExport.WriteBytesAsync( revision, path, protectedPaths, export );

    public Task WriteReportAsync( ValidationReportDocument report, string path, IEnumerable<string?> protectedPaths ) => ValidationReportExport.WriteAsync( report, path, protectedPaths );

    public Task WriteStyleLibraryAsync( IReadOnlyList<NamedStyle> styles, string path, IEnumerable<string?> protectedPaths ) => StyleLibrary.WriteAsync( styles, path, protectedPaths );

    public Task WriteReviewReportAsync( ComparisonReviewReport report, string path, IEnumerable<string?> protectedPaths ) => ComparisonReviewReports.WriteAsync( report, path, protectedPaths );

    public Task WriteBookDesignAsync( BookTheme design, BookDesignPalette? palette, string path, IEnumerable<string?> protectedPaths )
        => BookDesignFile.WriteAsync( design, palette, path, protectedPaths );

    public Task WriteWorkspaceAsync( CustomWorkspace workspace, string path, IEnumerable<string?> protectedPaths ) => CustomWorkspaceFile.WriteAsync( workspace, path, protectedPaths );

    public Task WriteAutomationPlanAsync( AutomationPlan plan, string path, IEnumerable<string?> protectedPaths ) => AutomationPlanFile.WriteAsync( plan, path, protectedPaths );

    public Task WriteAutomationReportAsync( AutomationRunReport report, string path, IEnumerable<string?> protectedPaths ) => AutomationRunReports.WriteAsync( report, path, protectedPaths );

    public Task WriteTransformRulesAsync( string serialized, string path, IEnumerable<string?> protectedPaths ) => TransformRuleFile.WriteAsync( serialized, path, protectedPaths );

    public Task WritePrintProfileAsync( PrintProfile profile, string path, IEnumerable<string?> protectedPaths ) => PrintProfileFile.WriteAsync( profile, path, protectedPaths );

    public Task WritePrintPdfAsync( ImmutableArray<byte> pdf, string path, IEnumerable<string?> protectedPaths ) => PrintOutputFiles.WritePdfAsync( pdf, path, protectedPaths );

    public Task WritePrintReportAsync( string report, string path, IEnumerable<string?> protectedPaths ) => PrintOutputFiles.WriteReportAsync( report, path, protectedPaths );

    public Task WritePrintDiagnosticsAsync( byte[] diagnostics, string path, IEnumerable<string?> protectedPaths ) => PrintOutputFiles.WriteDiagnosticsAsync( diagnostics, path, protectedPaths );

    public Task WriteProofingDictionaryAsync( string path, string language, IReadOnlyList<ProofingTerm> entries, IEnumerable<string?> protectedPaths )
        => ProofingDictionaryFile.WriteAsync( path, language, entries, protectedPaths );
}
