namespace Vipl.BookProof.PrintSetup;

/// <summary>
/// The paper formats the reader marked as favorites, listed first in every paper picker. Only catalog formats can be
/// favorites; an identifier the catalog no longer has is dropped when the file is read.
/// </summary>
public sealed class PaperFavorites( string path ) : StoredPapers( path, Known ), IPaperFavorites
{
    public const string SettingsFileName = "paper-favorites.json";

    public bool Contains( string id ) => Ids.Contains( id, StringComparer.Ordinal );

    /// <summary>Marks or unmarks a catalog format.</summary>
    public void SetFavorite( string id, bool favorite )
    {
        if ( Contains( id ) == favorite || PaperCatalog.Resolve( id ) is not { IsCustom: false } )
            return;
        Keep( favorite ? [ .. Ids, id ] : [ .. Ids.Where( kept => kept != id ) ] );
    }

    private static string[] Known( string[] ids ) => [ .. ids.Where( id => PaperCatalog.Resolve( id ) is { IsCustom: false } ).Distinct( StringComparer.Ordinal ) ];
}
