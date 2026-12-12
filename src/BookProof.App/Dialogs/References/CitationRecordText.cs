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
        string?[] parts = [ creators, metadata.Date, metadata.Title ?? record.Key.Item, metadata.Edition is null ? null : UiText.Format( ReferenceUiText.CitationRecordEdition, metadata.Edition ) ];
        return string.Join( " · ", parts.Where( part => !string.IsNullOrWhiteSpace( part ) ) );
    }

    /// <summary>No locator first, then each CSL locator term with its label.</summary>
    internal static ( string? Type, string Label )[] Locators() =>
        [ ( null, ReferenceUiText.CitationLocatorNone ), .. CitationLinks.LocatorTypes.Select( type => ( ( string? ) type, LocatorLabel( type ) ) ) ];

    private static string LocatorLabel( string type ) => type switch
    {
        "page" => ReferenceUiText.CitationLocatorPage,
        "chapter" => ReferenceUiText.CitationLocatorChapter,
        "section" => ReferenceUiText.CitationLocatorSection,
        "paragraph" => ReferenceUiText.CitationLocatorParagraph,
        _ => ReferenceUiText.CitationLocatorVolume
    };
}
