using System.Collections.Immutable;
using System.Text.Json.Serialization;
using Vipl.BookProof.Core;
using Vipl.BookProof.Preferences;
using Vipl.BookProof.Ribbon;

namespace Vipl.BookProof.Shell.Preferences;

[ JsonSerializable( typeof( NamedWorkspaceLayout[] ) ) ]
[ JsonSerializable( typeof( CustomWorkspace[] ) ) ]
internal sealed partial class LayoutPreferenceJson : JsonSerializerContext;

/// <summary>
/// The person's saved workspace layouts, kept beside the other preferences so every project can use them. A missing or
/// damaged file reads as no layouts and never prevents startup; a failed write leaves the previous file in place.
/// </summary>
public sealed class NamedLayoutStore( string settingsPath )
{
    private readonly PreferenceStore<NamedWorkspaceLayout[]> _store = new( settingsPath, [], LayoutPreferenceJson.Default.NamedWorkspaceLayoutArray,
        readOptions: SavedEntries.ForEntries<NamedWorkspaceLayout>( LayoutPreferenceJson.Default.Options ) );

    public ImmutableArray<NamedWorkspaceLayout> Read( IEnumerable<string> reserved ) => NamedLayouts.Normalize( _store.Read(), reserved );

    internal long Revision { get; private set; }

    /// <summary>Replaces the stored list; returns whether it was written.</summary>
    public bool Write( IReadOnlyList<NamedWorkspaceLayout> layouts )
    {
        if ( !_store.TryWrite( [ .. layouts ] ) )
            return false;
        Revision ++;
        return true;
    }
}
