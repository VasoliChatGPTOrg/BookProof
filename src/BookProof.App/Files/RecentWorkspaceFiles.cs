using System.Text.Json;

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
    private static readonly object Gate = new();

    internal RecentWorkspaceFile[] Read()
    {
        lock ( Gate )
        {
            try
            {
                if ( !File.Exists( settingsPath ) )
                    return [];
                var entries = JsonSerializer.Deserialize<RecentWorkspaceFile?[]>( File.ReadAllText( settingsPath ) ) ?? [];
                return [ .. entries.OfType<RecentWorkspaceFile>().Where( entry => Enum.IsDefined( entry.Kind ) && Path.IsPathFullyQualified( entry.Path ?? "" ) ) ];
            }
            catch ( Exception ex ) when ( ex is IOException or JsonException or UnauthorizedAccessException )
            {
                return [];
            }
        }
    }

    internal void Remember( RecentFileKind kind, string path )
    {
        lock ( Gate )
        {
            try
            {
                var entry = new RecentWorkspaceFile( kind, Path.GetFullPath( path ) );
                var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
                var entries = Read().Where( item => item.Kind != kind || !item.Path.Equals( entry.Path, comparison ) ).Prepend( entry )
                    .GroupBy( item => item.Kind == RecentFileKind.Project ).SelectMany( group => group.Take( MaximumPerList ) );
                PreferenceFile.WriteJson( settingsPath, entries.ToArray() );
            }
            catch ( Exception ex ) when ( ex is IOException or UnauthorizedAccessException )
            {
                // A read-only preferences directory does not change the outcome of a successful book open or save.
            }
        }
    }
}
