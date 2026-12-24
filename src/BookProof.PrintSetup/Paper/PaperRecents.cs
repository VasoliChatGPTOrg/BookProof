namespace Vipl.BookProof.PrintSetup;

/// <summary>The sizes chosen last, which the paper menus of the ribbon offer. The host owns persistence and any failed write.</summary>
public interface IPaperRecents
{
    /// <summary>The formats and custom sizes chosen last, the latest first.</summary>
    IReadOnlyList<string> Ids { get; }

    void Use( string id );
}

/// <summary>
/// The paper sizes a person chose last (#415: "recently used"), for every project. A common format is not kept, because the
/// paper menus always offer it; the sizes kept are as many as the menu has room for beside the common ones.
/// </summary>
public sealed class PaperRecents( string path ) : StoredPapers( path, Known ), IPaperRecents
{
    public const string SettingsFileName = "paper-recents.json";

    /// <summary>The sizes that fit in a paper menu beside the common formats.</summary>
    private static int Limit => PaperCatalog.ShortListLimit - PaperCatalog.Common.Length;

    /// <summary>Puts a size first.</summary>
    public void Use( string id )
    {
        var changed = Known( [ id, .. Ids ] );
        if ( !changed.SequenceEqual( Ids ) )
        {
            Keep( changed );
        }
    }

    private static string[] Known( string[] ids ) =>
    [
        .. ids.Where( id => PaperCatalog.Resolve( id ) is { } format && !PaperCatalog.Common.Contains( format ) )
            .Distinct( StringComparer.Ordinal )
            .Take( Limit )
    ];
}
