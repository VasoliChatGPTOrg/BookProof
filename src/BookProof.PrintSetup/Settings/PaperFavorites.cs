using Vipl.BookProof.Preferences;

namespace Vipl.BookProof.PrintSetup;

/// <summary>
/// The paper formats the reader marked as favorites, listed first in every paper picker. Only catalog formats can be
/// favorites; an identifier the catalog no longer has is dropped when the file is read.
/// </summary>
public sealed class PaperFavorites( string path ) : IPaperFavorites
{
    public const string SettingsFileName = "paper-favorites.json";

    private readonly PreferenceStore<string[]> _store = new( path, [], PrintPreferenceJson.Default.StringArray, normalize: Known );

    public bool Contains( string id ) => _store.Current.Contains( id, StringComparer.Ordinal );

    /// <summary>Marks or unmarks a catalog format; the favorites stay as they were when they cannot be saved.</summary>
    public void SetFavorite( string id, bool favorite )
    {
        if ( Contains( id ) == favorite || PaperCatalog.Resolve( id ) is not { IsCustom: false } )
            return;
        string[] changed = favorite ? [ .. _store.Current, id ] : [ .. _store.Current.Where( kept => kept != id ) ];
        _store.TryWrite( changed );
    }

    private static string[] Known( string[] ids ) => [ .. ids.Where( id => PaperCatalog.Resolve( id ) is { IsCustom: false } ).Distinct( StringComparer.Ordinal ) ];
}
