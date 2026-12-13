using Vipl.BookProof.Ribbon;

namespace Vipl.BookProof.App.Search;

/// <summary>Matches the non-text places of loaded books and the comparison against a Search Everywhere query.</summary>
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

    private static bool Matches( string? value, string query ) => value?.Contains( query, StringComparison.CurrentCultureIgnoreCase ) == true;

    /// <summary>Comparison changes whose original or revised text contains the query.</summary>
    internal static IReadOnlyList<PlaceMatch> Changes( IEnumerable<TextChange> changes, string scope, string query, int limit ) => [ .. changes
        .Where( change => Matches( change.BeforeText, query ) || Matches( change.AfterText, query ) )
        .Take( limit )
        .Select( change => new PlaceMatch( SearchCategory.Changes, change.BeforeText + " → " + change.AfterText, UiText.Format( UiText.FindChangeLocation, change.Number, change.Category, scope ), change ) ) ];
}
