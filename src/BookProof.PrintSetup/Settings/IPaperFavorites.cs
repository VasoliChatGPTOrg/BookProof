namespace Vipl.BookProof.PrintSetup;

/// <summary>Catalog favorites shared by the paper pickers. The host owns persistence and any failed write.</summary>
public interface IPaperFavorites
{
    bool Contains( string id );

    void SetFavorite( string id, bool favorite );
}
