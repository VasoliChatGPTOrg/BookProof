namespace Vipl.BookProof.References;

/// <summary>Localized titles, locations and source details for the project's used references.</summary>
public static class ReferenceUsageText
{
    public static string Summary( ReferenceUsage usage ) => ReferenceUiText.Format( ReferenceUiText.ReferenceUsageSummary,
        usage.References.Length, usage.Used, usage.Unused, usage.Citations, usage.NotFound );

    /// <summary>How often the revision cites a record.</summary>
    public static string Uses( UsedReference reference ) => reference.Locations.IsEmpty
        ? ReferenceUiText.ReferenceUsageNotCited
        : ReferenceUiText.Format( ReferenceUiText.ReferenceUsageCitations, reference.Locations.Length );

    /// <summary>A found place with its position in reading order and its own locator, or a lost place with what happened to its text.</summary>
    public static string Row( ReferenceLocation location )
    {
        var anchor = location.Occurrence.Anchor;
        if ( !location.Found )
            return ReferenceUiText.Format( ReferenceUiText.ReferenceUsageLostRow, anchor.Path, anchor.Text, Problem( location.Status ) );
        var place = ReferenceUiText.Format( ReferenceUiText.ReferenceUsageLocationRow, location.Order, anchor.Path, anchor.Text );
        return location.Item is { LocatorType: { } type, LocatorValue: { } value }
            ? ReferenceUiText.Format( ReferenceUiText.ReferenceUsageLocatorRow, place, CitationRecordText.LocatorLabel( type ), value )
            : place;
    }

    /// <summary>What the record itself states beyond its row: kind, container, publication, identifiers, language and where it was imported from.</summary>
    public static string Details( BibliographicItem item )
    {
        var metadata = item.Metadata;
        string?[] parts = [ metadata.Type,
            metadata.Container,
            Labelled( CitationRecordText.LocatorLabel( "volume" ), metadata.Issue is null ? metadata.Volume : $"{metadata.Volume} ({metadata.Issue})".TrimStart() ),
            Labelled( CitationRecordText.LocatorLabel( "page" ), metadata.Pages ),
            metadata.PublisherPlace,
            metadata.Publisher,
            metadata.Series,
            metadata.SeriesNumber,
            metadata.Url,
            Labelled( "DOI", metadata.Doi ),
            Labelled( "ISBN", metadata.Isbn ),
            Labelled( "ISSN", metadata.Issn ),
            metadata.Language,
            ReferenceUiText.Format( ReferenceUiText.ReferenceUsageOrigin, item.Key.Provider, item.Key.Library ) ];
        return string.Join( " · ", parts.Where( part => !string.IsNullOrWhiteSpace( part ) ) );
        string? Labelled( string label, string? value ) => string.IsNullOrWhiteSpace( value ) ? null : label + " " + value;
    }

    private static string Problem( CitationAnchorStatus status ) => status switch
    {
        CitationAnchorStatus.Ambiguous => ReferenceUiText.ReferenceUsageAmbiguous,
        CitationAnchorStatus.TextChanged => ReferenceUiText.ReferenceUsageTextChanged,
        _ => ReferenceUiText.ReferenceUsageMissing
    };
}
