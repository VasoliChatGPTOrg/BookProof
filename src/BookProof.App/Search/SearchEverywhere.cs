using Vipl.BookProof.Ribbon;

namespace Vipl.BookProof.App.Search;

/// <summary>Group limits and localized captions for the Search Everywhere palette.</summary>
internal static class SearchEverywhere
{
    /// <summary>All shows the first results of each group; a single group shows up to this many.</summary>
    internal const int GroupPreviewLimit = 6, GroupLimit = 200;

    internal static string CategoryName( SearchCategory category ) => category switch
    {
        SearchCategory.Actions => UiText.SearchActions,
        SearchCategory.Text => UiText.Text,
        SearchCategory.Structure => UiText.BookStructure,
        SearchCategory.Files => UiText.SearchFiles,
        SearchCategory.Changes => UiText.Changes,
        _ => UiText.SearchAll
    };
}
