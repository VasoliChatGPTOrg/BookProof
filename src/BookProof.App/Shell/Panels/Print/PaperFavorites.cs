namespace Vipl.BookProof.App.Shell.Panels;

/// <summary>
/// The paper formats the reader marked as favorites, listed first in every paper picker. Only catalog formats can be
/// favorites; an identifier the catalog no longer has is dropped when the file is read.
/// </summary>
internal sealed class PaperFavorites( string path )
{
    internal const string SettingsFileName = "paper-favorites.json";

    private readonly PreferenceStore<string[]> _store = new( path, [], normalize: Known );

    internal string SettingsPath => _store.FilePath;

    internal bool Contains( string id ) => _store.Current.Contains( id, StringComparer.Ordinal );

    /// <summary>Marks or unmarks a catalog format; returns false and keeps the favorites when they cannot be saved.</summary>
    internal bool Set( string id, bool favorite )
    {
        if ( Contains( id ) == favorite || PaperCatalog.Resolve( id ) is not { IsCustom: false } )
            return true;
        string[] changed = favorite ? [ .. _store.Current, id ] : [ .. _store.Current.Where( kept => kept != id ) ];
        return _store.TryWrite( changed );
    }

    private static string[] Known( string[] ids ) => [ .. ids.Where( id => PaperCatalog.Resolve( id ) is { IsCustom: false } ).Distinct( StringComparer.Ordinal ) ];
}
