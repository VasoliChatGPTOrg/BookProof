namespace Vipl.BookProof.App.Files;

internal enum RecentFileKind
{
    Project, Revision, Original, Pdf
}

internal sealed record RecentWorkspaceFile( RecentFileKind Kind, string Path );

/// <summary>Local history of successful file operations. Display names never replace the paths or source roles used to reopen them.</summary>
internal sealed class RecentWorkspaceFiles( string settingsPath )
{
    private const int MaximumPerList = 8;
    private readonly PreferenceStore<RecentWorkspaceFile[]> _store = new( settingsPath, [], PreferenceJson.Default.RecentWorkspaceFileArray, normalize: Reopenable,
        readOptions: SavedEntries.ForEntries<RecentWorkspaceFile>( PreferenceJson.Default.Options ) );

    internal RecentWorkspaceFile[] Read() => _store.Read();

    internal void Remember( RecentFileKind kind, string path )
    {
        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        try
        {
            var entry = new RecentWorkspaceFile( kind, Path.GetFullPath( path ) );
            _store.Update( entries =>
            [
                .. entries.Where( item => item.Kind != kind || !item.Path.Equals( entry.Path, comparison ) )
                    .Prepend( entry )
                    .GroupBy( item => item.Kind == RecentFileKind.Project )
                    .SelectMany( group => group.Take( MaximumPerList ) )
            ] );
        }
        catch ( Exception error ) when ( PreferenceStore.IsUnavailable( error ) )
        {
            // A read-only preferences directory does not change the outcome of a successful book open or save.
        }
    }

    /// <summary>The stored entries that name a known role and a fully qualified path.</summary>
    private static RecentWorkspaceFile[] Reopenable( RecentWorkspaceFile[] entries ) =>
        [ .. entries.Where( entry => Enum.IsDefined( entry.Kind ) && Path.IsPathFullyQualified( entry.Path ) ) ];
}
