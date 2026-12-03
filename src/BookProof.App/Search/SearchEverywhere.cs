namespace Vipl.BookProof.App.Search;

/// <summary>The result groups of Search Everywhere, in the order All lists them.</summary>
internal enum SearchCategory
{
    All, Actions, Text, Structure, Files, Changes
}

/// <summary>
/// A Search Everywhere result that leads to a place rather than a command: a text match, a heading, ID or printed page, a
/// resource, or a comparison change. Text matches keep the books they were found in so navigation can detect later edits.
/// </summary>
internal sealed record PlaceMatch( SearchCategory Category, string Title, string Detail, object Target )
{
    public IReadOnlyDictionary<BookSide, Book>? SearchedBooks { get; init; }
}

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

    /// <summary>Headings, element IDs and printed page markers of the given content sources whose outline label contains the query.</summary>
    internal static IReadOnlyList<PlaceMatch> Structure( IEnumerable<SourceSearchInput> documents, string query, int limit, CancellationToken ct )
    {
        var matches = new List<PlaceMatch>();
        foreach ( var document in documents )
        {
            ct.ThrowIfCancellationRequested();
            foreach ( var landmark in Book.GetSourceOutline( document.Source ).Where( landmark => Matches( landmark.Label, query ) ) )
            {
                var location = new DocumentLocation( document.Side, document.Path, landmark.Id )
                {
                    SourceOffset = landmark.Offset
                };
                matches.Add( new( SearchCategory.Structure, landmark.Label, UiText.Format( UiText.SearchStructureDetail, document.Side, document.Path, landmark.Line ), location ) );
                if ( matches.Count >= limit )
                    return matches;
            }
        }

        return matches;
    }

    /// <summary>Resources of the loaded books whose path contains the query; opening one shows it in its book pane.</summary>
    internal static IReadOnlyList<PlaceMatch> Files( IEnumerable<( BookSide Side, Book Book )> books, string query, int limit ) => [ .. books
        .SelectMany( loaded => loaded.Book.GetResourceCatalog().Where( resource => resource.IsText && Matches( resource.Path, query ) ).Select( resource => ( loaded.Side, resource.Path ) ) )
        .Take( limit )
        .Select( file => new PlaceMatch( SearchCategory.Files, file.Path, UiText.Format( UiText.TwoPartDetail, file.Side, file.Path ), new DocumentLocation( file.Side, file.Path ) ) ) ];

    /// <summary>Comparison changes whose original or revised text contains the query.</summary>
    internal static IReadOnlyList<PlaceMatch> Changes( IEnumerable<TextChange> changes, string scope, string query, int limit ) => [ .. changes
        .Where( change => Matches( change.BeforeText, query ) || Matches( change.AfterText, query ) )
        .Take( limit )
        .Select( change => new PlaceMatch( SearchCategory.Changes, change.BeforeText + " → " + change.AfterText, UiText.Format( UiText.FindChangeLocation, change.Number, change.Category, scope ), change ) ) ];
}
