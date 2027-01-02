using System.Runtime.InteropServices;
using Avalonia.Platform.Storage;
using Vipl.BookProof.Ribbon;
using Vipl.BookProof.Shell;

namespace Vipl.BookProof.App.Files;

/// <summary>Uses the window's native storage provider for paths and the Core writers for atomic output.</summary>
/// <remarks>
/// A picker that gives no usable path gives a document, and <see cref="PickedDocuments"/> stands between it and the commands. On iOS a picked
/// file has a path, but the system allows it only through the picked object.
/// </remarks>
internal sealed class WorkspaceStorage( PickedDocuments? documents = null ) : IWorkspaceStorage
{
    private readonly PickedDocuments _documents = documents ?? new( PickedDocuments.DefaultRoot );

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
        return picked is [ var file, .. ] ? UsablePath( file ) ?? await _documents.OpenAsync( new StorageDocument( file ) ) : null;
    }

    public async Task<string?> SavePathAsync( IStorageProvider storage, string name, string pattern )
    {
        var picked = await storage.SaveFilePickerAsync( SaveOptions( name, pattern, OperatingSystem.IsAndroid() ) );
        if ( picked is null )
            return null;
        return UsablePath( picked ) is { } path ? FilePatterns.WithExtension( path, pattern, File.Exists ) : await _documents.PlaceAsync( new StorageDocument( picked ) );
    }

    private static string? UsablePath( IStorageFile file ) => OperatingSystem.IsIOS() ? null : file.TryGetLocalPath();

    public Task RefreshAsync( IStorageProvider storage, string path )
    {
        _documents.Reopen = async access => await storage.OpenFileBookmarkAsync( access ) is { } file ? new StorageDocument( file ) : null;
        return _documents.RefreshAsync( path );
    }

    public bool CanWrite( string path ) => _documents.CanWrite( path );

    /// <summary>The save dialog for a path. A dialog without a title of its own shows the name of the running program on Linux.</summary>
    /// <remarks>
    /// Run 2725 (#575): Avalonia for Android appends the default extension to every suggested name, so a book was offered as
    /// "book.epub.epub". There a name that has its extension goes without the default one.
    /// </remarks>
    internal static FilePickerSaveOptions SaveOptions( string name, string pattern, bool appendsExtension = false )
    {
        var extension = FilePatterns.Extension( pattern );
        return new()
        {
            Title = UiText.SaveFileTitle,
            SuggestedFileName = name,
            DefaultExtension = appendsExtension && name.EndsWith( extension, StringComparison.OrdinalIgnoreCase ) ? null : extension.TrimStart( '.' ),
            ShowOverwritePrompt = true,
            FileTypeChoices = [ new( pattern )
            {
                Patterns = [ pattern ]
            } ]
        };
    }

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
        return picked is null ? null : new StorageDocument( picked );
    }

    private sealed class StorageDocument( IStorageFile file ) : IPickedDocument
    {
        public string Name => file.Name;

        public string Address => file.Path.ToString();

        public Task<Stream> OpenReadAsync() => file.OpenReadAsync();

        public async Task<string?> KeepAccessAsync() => file.CanBookmark ? await file.SaveBookmarkAsync() : null;

        public Task<Stream> OpenWriteAsync() => file.OpenWriteAsync();

        public void Dispose() => file.Dispose();
    }

    public Task SaveProjectAsync( ReviewProject project, string path ) =>
        _documents.WriteAsync( path, project.SaveAsync( path ) );

    public Task WriteRevisionAsync( Book revision, string path, IEnumerable<string?> protectedPaths ) =>
        _documents.WriteAsync( path, EpubExport.WriteCopyAsync( revision, path, protectedPaths ) );

    public Task WriteRevisionBytesAsync( Book revision, string path, IEnumerable<string?> protectedPaths, Func<Task<byte[]>> export ) =>
        _documents.WriteAsync( path, EpubExport.WriteBytesAsync( revision, path, protectedPaths, export ) );

    public Task WriteReportAsync( ValidationReportDocument report, string path, IEnumerable<string?> protectedPaths ) =>
        _documents.WriteAsync( path, ValidationReportExport.WriteAsync( report, path, protectedPaths ) );

    public Task WriteStyleLibraryAsync( IReadOnlyList<NamedStyle> styles, string path, IEnumerable<string?> protectedPaths ) =>
        _documents.WriteAsync( path, StyleLibrary.WriteAsync( styles, path, protectedPaths ) );

    public Task WriteReviewReportAsync( ComparisonReviewReport report, string path, IEnumerable<string?> protectedPaths ) =>
        _documents.WriteAsync( path, ComparisonReviewReports.WriteAsync( report, path, protectedPaths ) );

    public Task WriteBookDesignAsync( BookTheme design, BookDesignPalette? palette, string path, IEnumerable<string?> protectedPaths ) =>
        _documents.WriteAsync( path, BookDesignFile.WriteAsync( design, palette, path, protectedPaths ) );

    public Task WriteWorkspaceAsync( CustomWorkspace workspace, string path, IEnumerable<string?> protectedPaths ) =>
        _documents.WriteAsync( path, CustomWorkspaceFile.WriteAsync( workspace, path, protectedPaths ) );

    public Task WriteAutomationPlanAsync( AutomationPlan plan, string path, IEnumerable<string?> protectedPaths ) =>
        _documents.WriteAsync( path, AutomationPlanFile.WriteAsync( plan, path, protectedPaths ) );

    public Task WriteAutomationReportAsync( AutomationRunReport report, string path, IEnumerable<string?> protectedPaths ) =>
        _documents.WriteAsync( path, AutomationRunReports.WriteAsync( report, path, protectedPaths ) );

    public Task WriteXhtmlAsync( string source, string path, IEnumerable<string?> protectedPaths ) =>
        _documents.WriteAsync( path, XhtmlExport.WriteAsync( source, path, protectedPaths ) );

    public Task WriteTransformRulesAsync( string serialized, string path, IEnumerable<string?> protectedPaths ) =>
        _documents.WriteAsync( path, TransformRuleFile.WriteAsync( serialized, path, protectedPaths ) );

    public Task WritePrintProfileAsync( PrintProfile profile, string path, IEnumerable<string?> protectedPaths ) =>
        _documents.WriteAsync( path, PrintProfileFile.WriteAsync( profile, path, protectedPaths ) );

    public Task WritePrintPdfAsync( ImmutableArray<byte> pdf, string path, IEnumerable<string?> protectedPaths ) =>
        _documents.WriteAsync( path, PrintOutputFiles.WritePdfAsync( pdf, path, protectedPaths ) );

    public Task WritePrintReportAsync( string report, string path, IEnumerable<string?> protectedPaths ) =>
        _documents.WriteAsync( path, PrintOutputFiles.WriteReportAsync( report, path, protectedPaths ) );

    public Task WritePrintDiagnosticsAsync( byte[] diagnostics, string path, IEnumerable<string?> protectedPaths ) =>
        _documents.WriteAsync( path, PrintOutputFiles.WriteDiagnosticsAsync( diagnostics, path, protectedPaths ) );

    public Task WriteProofingDictionaryAsync( string path, string language, IReadOnlyList<ProofingTerm> entries, IEnumerable<string?> protectedPaths ) =>
        _documents.WriteAsync( path, ProofingDictionaryFile.WriteAsync( path, language, entries, protectedPaths ) );
}
