using Vipl.BookProof.Ribbon;

namespace Vipl.BookProof.Navigation;

/// <summary>Group limits and localized captions for the Search Everywhere palette.</summary>
public static class SearchEverywhere
{
    /// <summary>All shows the first results of each group; a single group shows up to this many.</summary>
    public const int GroupPreviewLimit = 6, GroupLimit = 200;

    public static string CategoryName( SearchCategory category ) => category switch
    {
        SearchCategory.Actions => NavigationText.SearchActions,
        SearchCategory.Text => ControlsText.Text,
        SearchCategory.Structure => NavigationText.BookStructure,
        SearchCategory.Files => NavigationText.SearchFiles,
        SearchCategory.Changes => ControlsText.Changes,
        _ => NavigationText.SearchAll
    };
}
