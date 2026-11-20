using Avalonia.Platform.Storage;
using Avalonia.Media.Imaging;

namespace BookProof.App.Files;

/// <summary>Uses the window's native storage provider for paths and the Core writers for atomic output.</summary>
internal sealed class WorkspaceStorage : IWorkspaceStorage
{
    public Task<ImageAsset> ReadImageAsync( string path, CancellationToken ct ) => Task.Run( async () =>
    {
        if ( new FileInfo( path ).Length > Book.MaximumResourceBytes )
        {
            throw new InvalidDataException( BookProof.Core.Localization.ErrorText.ImageExceedsResourceLimit );
        }
        var bytes = await File.ReadAllBytesAsync( path, ct ).ConfigureAwait( false );
        var asset = ImageAsset.Create( path, bytes );
        using var stream = new MemoryStream( bytes, writable: false );
        using var bitmap = new Bitmap( stream );
        ct.ThrowIfCancellationRequested();
        return asset;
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
        return picked.FirstOrDefault()?.TryGetLocalPath();
    }

    public async Task<string?> SavePathAsync( IStorageProvider storage, string name, string pattern )
        => ( await storage.SaveFilePickerAsync( new FilePickerSaveOptions
        {
            SuggestedFileName = name,
            ShowOverwritePrompt = true,
            FileTypeChoices = [ new( pattern )
            {
                Patterns = [ pattern ]
            } ]
        } ) )?.TryGetLocalPath();

    public Task SaveProjectAsync( ReviewProject project, string path ) => project.SaveAsync( path );

    public Task WriteRevisionAsync( Book revision, string path, IEnumerable<string?> protectedPaths ) => EpubExport.WriteCopyAsync( revision, path, protectedPaths );

    public Task WriteReportAsync( ValidationReportDocument report, string path, IEnumerable<string?> protectedPaths ) => ValidationReportExport.WriteAsync( report, path, protectedPaths );
}
