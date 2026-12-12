namespace Vipl.BookProof.References;

/// <summary>How the citation dialogs name library records and locator terms.</summary>
public static class CitationRecordText
{
    /// <summary>Creators, date, title and edition, so editions of one work can be told apart.</summary>
    public static string Describe( BibliographicItem record )
    {
        var metadata = record.Metadata;
        var creators = string.Join( "; ", metadata.Creators.Select( CreatorName ) );
        var edition = metadata.Edition is null ? null : ReferenceUiText.Format( ReferenceUiText.CitationRecordEdition, metadata.Edition );
        string?[] parts = [ creators, metadata.Date, metadata.Title ?? record.Key.Item, edition ];
        return string.Join( " · ", parts.Where( part => !string.IsNullOrWhiteSpace( part ) ) );
    }

    private static string CreatorName( BibliographicCreator creator ) =>
        creator.Literal ?? string.Join( ", ", new[] { creator.Family, creator.Given }.Where( part => !string.IsNullOrWhiteSpace( part ) ) );

    /// <summary>No locator first, then each CSL locator term with its label.</summary>
    public static ( string? Type, string Label )[] Locators() =>
        [ ( null, ReferenceUiText.CitationLocatorNone ), .. CitationLinks.LocatorTypes.Select( type => ( ( string? ) type, LocatorLabel( type ) ) ) ];

    internal static string LocatorLabel( string type ) => type switch
    {
        "page" => ReferenceUiText.CitationLocatorPage,
        "chapter" => ReferenceUiText.CitationLocatorChapter,
        "section" => ReferenceUiText.CitationLocatorSection,
        "paragraph" => ReferenceUiText.CitationLocatorParagraph,
        "volume" => ReferenceUiText.CitationLocatorVolume,
        _ => type
    };
}
