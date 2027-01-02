using System.Text.Json.Serialization;
using Vipl.BookProof.Preferences;

namespace Vipl.BookProof.Shell.Preferences;

public enum RecentFileKind
{
    Project, Revision, Original, Pdf
}

public sealed record RecentWorkspaceFile( RecentFileKind Kind, string Path, bool Pinned = false );

/// <summary>Local history of successful file operations. Display names never replace the paths or source roles used to reopen them.</summary>
public sealed class RecentWorkspaceFiles( string settingsPath )
{
    private const int MaximumPerList = 8;
    private readonly PreferenceStore<RecentWorkspaceFile[]> _store = new( settingsPath, [], RecentFileJson.Default.RecentWorkspaceFileArray, normalize: Reopenable,
        readOptions: SavedEntries.ForEntries<RecentWorkspaceFile>( RecentFileJson.Default.Options ) );

    public RecentWorkspaceFile[] Read() => _store.Read();

    public void Remember( RecentFileKind kind, string path, RecentWorkspaceFile? relocated = null )
    {
        try
        {
            var entry = new RecentWorkspaceFile( kind, Path.GetFullPath( path ) );
            _store.TryUpdate( entries =>
            {
                var index = IndexOf( entries, entry );
                var previous = relocated?.Kind == kind ? IndexOf( entries, relocated ) : - 1;
                if ( previous >= 0 && previous != index )
                {
                    var updated = entry with
                    {
                        Pinned = entries[ previous ].Pinned || index >= 0 && entries[ index ].Pinned
                    };
                    return Ordered( entries.Select( ( item, position ) => position == previous ? updated : item )
                        .Where( ( _, position ) => position != index ) );
                }
                if ( index >= 0 && entries[ index ].Pinned )
                    return null;
                return Ordered( entries.Where( ( _, position ) => position != index ).Prepend( entry ) );
            } );
        }
        catch ( Exception error ) when ( PreferenceStore.IsUnavailable( error ) )
        {
            // A path that cannot be remembered does not change the outcome of a successful open or save.
        }
    }

    private static int IndexOf( RecentWorkspaceFile[] entries, RecentWorkspaceFile entry )
    {
        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        return Array.FindIndex( entries, item => item.Kind == entry.Kind && item.Path.Equals( entry.Path, comparison ) );
    }

    // Pinned items keep their relative order and do not compete with the eight most recent opens.
    private static RecentWorkspaceFile[] Ordered( IEnumerable<RecentWorkspaceFile> entries ) =>
    [
        .. entries.GroupBy( item => item.Kind == RecentFileKind.Project )
            .SelectMany( group => group.Where( item => item.Pinned ).Concat( group.Where( item => !item.Pinned ).Take( MaximumPerList ) ) )
    ];

    public bool TogglePin( RecentWorkspaceFile entry ) => _store.TryUpdate( entries =>
    {
        var index = IndexOf( entries, entry );
        if ( index < 0 || entries[ index ].Pinned != entry.Pinned )
            return null;
        var updated = entries[ index ] with
        {
            Pinned = !entry.Pinned
        };
        return Ordered( entries.Where( ( _, position ) => position != index ).Prepend( updated ) );
    } );

    public bool Move( RecentWorkspaceFile entry, RecentWorkspaceFile neighbor ) => _store.TryUpdate( entries =>
    {
        var index = IndexOf( entries, entry );
        var target = IndexOf( entries, neighbor );
        if ( index < 0 || target < 0 || Math.Abs( index - target ) != 1 )
            return null;
        if ( entries[ index ].Pinned != entry.Pinned || entries[ target ].Pinned != entry.Pinned
            || ( neighbor.Kind == RecentFileKind.Project ) != ( entry.Kind == RecentFileKind.Project ) )
            return null;
        var reordered = entries.ToArray();
        ( reordered[ index ], reordered[ target ] ) = ( reordered[ target ], reordered[ index ] );
        return reordered;
    } );

    /// <summary>The stored entries that name a known role and a fully qualified path.</summary>
    private static RecentWorkspaceFile[] Reopenable( RecentWorkspaceFile[] entries ) =>
        [ .. entries.Where( entry => Enum.IsDefined( entry.Kind ) && Path.IsPathFullyQualified( entry.Path ) ) ];
}

[ JsonSerializable( typeof( RecentWorkspaceFile[] ) ) ]
internal sealed partial class RecentFileJson : JsonSerializerContext;
