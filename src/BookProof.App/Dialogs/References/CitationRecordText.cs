namespace Vipl.BookProof.App.Dialogs.References;

/// <summary>How the citation dialogs name library records and locator terms.</summary>
internal static class CitationRecordText
{
    /// <summary>Creators, date, title and edition, so editions of one work can be told apart.</summary>
    internal static string Describe( BibliographicItem record )
    {
        var metadata = record.Metadata;
        var creators = string.Join( "; ",
            metadata.Creators.Select( creator => creator.Literal ?? string.Join( ", ", new[] { creator.Family, creator.Given }.Where( part => !string.IsNullOrWhiteSpace( part ) ) ) ) );
        string?[] parts = [ creators, metadata.Date, metadata.Title ?? record.Key.Item, metadata.Edition is null ? null : UiText.Format( UiText.CitationRecordEdition, metadata.Edition ) ];
        return string.Join( " · ", parts.Where( part => !string.IsNullOrWhiteSpace( part ) ) );
    }

    /// <summary>No locator first, then each CSL locator term with its label.</summary>
    internal static ( string? Type, string Label )[] Locators() =>
        [ ( null, UiText.CitationLocatorNone ), .. CitationLinks.LocatorTypes.Select( type => ( ( string? ) type, LocatorLabel( type ) ) ) ];

    private static string LocatorLabel( string type ) => type switch
    {
        "page" => UiText.CitationLocatorPage,
        "chapter" => UiText.CitationLocatorChapter,
        "section" => UiText.CitationLocatorSection,
        "paragraph" => UiText.CitationLocatorParagraph,
        _ => UiText.CitationLocatorVolume
    };
}
