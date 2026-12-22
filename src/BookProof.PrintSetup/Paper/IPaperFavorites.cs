namespace Vipl.BookProof.PrintSetup;

/// <summary>Catalog favorites shared by the paper pickers. The host owns persistence and any failed write.</summary>
public interface IPaperFavorites
{
    /// <summary>The favorites in the order they were marked.</summary>
    IReadOnlyList<string> Ids { get; }

    bool Contains( string id );

    void SetFavorite( string id, bool favorite );
}
