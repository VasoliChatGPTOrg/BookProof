namespace Vipl.BookProof.App.Files;

/// <summary>
/// The person's saved workspace layouts, kept beside the other preferences so every project can use them. A missing or
/// damaged file reads as no layouts and never prevents startup; a failed write leaves the previous file in place.
/// </summary>
internal sealed class NamedLayoutStore( string settingsPath )
{
    private readonly PreferenceStore<NamedWorkspaceLayout[]> _store = new( settingsPath, [], PreferenceJson.Default.NamedWorkspaceLayoutArray,
        readOptions: SavedEntries.ForEntries<NamedWorkspaceLayout>( PreferenceJson.Default.Options ) );

    internal ImmutableArray<NamedWorkspaceLayout> Read( IEnumerable<string> reserved ) => NamedLayouts.Normalize( _store.Read(), reserved );

    /// <summary>Replaces the stored list; returns whether it was written.</summary>
    internal bool Write( IReadOnlyList<NamedWorkspaceLayout> layouts ) => _store.TryWrite( [ .. layouts ] );
}
