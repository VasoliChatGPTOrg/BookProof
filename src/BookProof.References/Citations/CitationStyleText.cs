namespace Vipl.BookProof.References;

/// <summary>Shared wording for style selection, bibliography settings and refresh previews.</summary>
public static class CitationStyleText
{
    /// <summary>The most processor findings the dialog lists; the count names the rest.</summary>
    private const int ShownFindings = 5;

    /// <summary>The length of an ISO 8601 date at the start of a style's info/updated value.</summary>
    private const int UpdatedDateLength = 10;

    public static string LocaleName( string locale ) => locale switch
    {
        "en-US" => ReferenceUiText.CitationLocaleEnglishUnitedStates,
        "sr-Latn-RS" => ReferenceUiText.CitationLocaleSerbianLatin,
        "sr-Cyrl-RS" => ReferenceUiText.CitationLocaleSerbianCyrillic,
        _ => locale
    };

    private static string FormatName( string? format ) => format switch
    {
        "author-date" => ReferenceUiText.CitationFormatAuthorDate,
        "author" => ReferenceUiText.CitationFormatAuthor,
        "numeric" => ReferenceUiText.CitationFormatNumeric,
        "label" => ReferenceUiText.CitationFormatLabel,
        "note" => ReferenceUiText.CitationFormatNote,
        _ => ReferenceUiText.CitationFormatUnknown
    };

    /// <summary>The citation format the project style defines, and whether it has a bibliography at all; a saved style that cannot be read names its problem.</summary>
    public static string Bibliography( CitationStyleOption? style, string? problem )
    {
        if ( style is null )
            return problem ?? "";
        var text = ReferenceUiText.Format( ReferenceUiText.BibliographySettingsCitationFormat, FormatName( style.Style.CitationFormat ),
            style.Style.IsNoteStyle ? ReferenceUiText.BibliographySettingsNoteStyle : ReferenceUiText.BibliographySettingsInTextStyle, style.Title );
        return style.Style.HasBibliography ? text : text + Environment.NewLine + ReferenceUiText.Format( ReferenceUiText.BibliographySettingsNoBibliography, style.Title );
    }

    public static string Details( CitationStyleOption option, CitationStyleResolution saved )
    {
        var style = option.Style;
        var origin = option.Origin == CitationStyleOrigin.Bundled ? ReferenceUiText.CitationStyleOriginBundled : ReferenceUiText.CitationStyleOriginImported;
        var updated = style.Updated is { Length: >= UpdatedDateLength } date ? date[ .. UpdatedDateLength ] : style.Updated ?? "";
        var details = ReferenceUiText.Format( ReferenceUiText.CitationStyleDetails, origin, FormatName( style.CitationFormat ), updated );
        return option == saved.Option && saved.VersionChanged
            ? details + Environment.NewLine + ReferenceUiText.Format( ReferenceUiText.CitationStyleVersionChanged, style.Updated ?? "" )
            : details;
    }

    /// <summary>What a preview leaves unrendered: the count and the first findings, or that it renders everything it uses.</summary>
    public static string Findings( ImmutableArray<CslFinding> findings ) => findings.IsEmpty ? ReferenceUiText.CitationStyleAllRendered : string.Join( Environment.NewLine,
        [ ReferenceUiText.Format( ReferenceUiText.CitationStyleFindings, findings.Length ), .. findings.Take( ShownFindings ).Select( finding => "• " + finding.Message ) ] );
}
