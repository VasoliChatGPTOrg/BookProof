using Avalonia.Platform.Storage;
using Microsoft.Extensions.DependencyInjection;

/// <summary>Replaces individual pickers and writers for one test window and uses the native storage for the rest.</summary>
internal sealed class ScriptedStorage : IWorkspaceStorage
{
    private readonly WorkspaceStorage _native = new();

    internal Func<string, string[], Task<string?>>? Pick { get; set; }
    internal Func<string, string, Task<string?>>? SavePath { get; set; }
    internal Func<ReviewProject, string, Task>? SaveProject { get; set; }
    internal Func<Book, string, IEnumerable<string?>, Task>? WriteRevision { get; set; }
    internal Func<ValidationReportDocument, string, IEnumerable<string?>, Task>? WriteReport { get; set; }

    internal static void Register( IServiceCollection services ) => services.AddSingleton<IWorkspaceStorage, ScriptedStorage>();

    public Task<string?> PickAsync( IStorageProvider storage, string title, string[] patterns )
        => Pick?.Invoke( title, patterns ) ?? _native.PickAsync( storage, title, patterns );

    public Task<string?> SavePathAsync( IStorageProvider storage, string name, string pattern )
        => SavePath?.Invoke( name, pattern ) ?? _native.SavePathAsync( storage, name, pattern );

    public Task SaveProjectAsync( ReviewProject project, string path )
        => SaveProject?.Invoke( project, path ) ?? _native.SaveProjectAsync( project, path );

    public Task WriteRevisionAsync( Book revision, string path, IEnumerable<string?> protectedPaths )
        => WriteRevision?.Invoke( revision, path, protectedPaths ) ?? _native.WriteRevisionAsync( revision, path, protectedPaths );

    public Task WriteReportAsync( ValidationReportDocument report, string path, IEnumerable<string?> protectedPaths )
        => WriteReport?.Invoke( report, path, protectedPaths ) ?? _native.WriteReportAsync( report, path, protectedPaths );
}

internal static class ScriptedStorageAccess
{
    extension( StudioWindow studio )
    {
        /// <summary>The scripted storage registered for a window opened by the test suite.</summary>
        internal ScriptedStorage Files => studio.Storage as ScriptedStorage ?? throw new InvalidOperationException( "Open the window with scripted storage." );
    }
}
