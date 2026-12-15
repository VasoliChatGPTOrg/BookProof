using Vipl.BookProof.Formatting.Localization;

namespace Vipl.BookProof.App.Documents.Fonts;

internal enum FontSource
{
    Book, Generic, Installed, Missing
}

/// <summary>A font family offered for the selection, with where it comes from. The caption names book and missing families as such.</summary>
internal sealed record FontChoice( string Family, FontSource Source )
{
    public override string ToString() => Source switch
    {
        FontSource.Book => UiText.Format( FormattingText.BookFontChoice, Family ),
        FontSource.Generic => UiText.Format( FormattingText.GenericFontChoice, Family ),
        FontSource.Missing => UiText.Format( FormattingText.MissingFontChoice, Family ),
        _ => Family
    };
}

/// <summary>
/// The font families BookProof offers and renders: families the book declares with @font-face, the CSS generic families,
/// and the families installed on this system, which the platform font manager reports once per run.
/// </summary>
internal static class FontCatalog
{
    private static readonly Lazy<ImmutableSortedSet<string>> InstalledFamilies = new( () => FontManager.Current.SystemFonts
        .Select( family => family.Name )
        .Where( name => name.Length > 0 )
        .ToImmutableSortedSet( StringComparer.OrdinalIgnoreCase ) );

    internal static IReadOnlyCollection<string> Installed => InstalledFamilies.Value;

    private static bool IsInstalled( string family ) => InstalledFamilies.Value.Contains( family );

    /// <summary>The book's declared families, then the generic families, then every installed family, each family once.</summary>
    internal static ImmutableArray<FontChoice> Choices( Book? book )
    {
        var declared = book is null ? [] : FontFamilies.Declared( book ).Select( font => new FontChoice( font.Family, FontSource.Book ) );
        var generic = CssFontFamilies.Generic.Select( family => new FontChoice( family, FontSource.Generic ) );
        var installed = Installed.Select( family => new FontChoice( family, FontSource.Installed ) );
        return [ .. declared.Concat( generic ).Concat( installed ).DistinctBy( choice => choice.Family, StringComparer.OrdinalIgnoreCase ) ];
    }

    /// <summary>The offered choice for the first family of a CSS font-family value, or a missing choice when nothing offers it.</summary>
    internal static FontChoice? Selected( IReadOnlyList<FontChoice> choices, string? css ) => FontFamilies.Parse( css ) is [ var first, .. ]
        ? choices.FirstOrDefault( choice => string.Equals( choice.Family, first, StringComparison.OrdinalIgnoreCase ) ) ?? new FontChoice( first, FontSource.Missing )
        : null;

    /// <summary>
    /// The face that renders a CSS font-family value: the first family in the list that is generic, embedded in the book with
    /// faces that load, or installed. Other families fall through as in a reader without them, and the bundled serif ends the list.
    /// </summary>
    internal static FontFamily Resolve( string? css, IReadOnlyDictionary<string, FontFamily>? bookFaces = null )
    {
        foreach ( var family in FontFamilies.Parse( css ) )
        {
            if ( Generic( family ) is { } face )
                return face;
            if ( bookFaces?.GetValueOrDefault( family ) is { } embedded )
                return embedded;
            if ( IsInstalled( family ) )
                return new FontFamily( family );
        }
        return Serif;
    }

    private static FontFamily? Generic( string family ) => family.ToLowerInvariant() switch
    {
        CssFontFamilies.SansSerif or CssFontFamilies.SystemUi => FontFamily.Default,
        CssFontFamilies.Monospace => Mono,
        CssFontFamilies.Serif or CssFontFamilies.Cursive or CssFontFamilies.Fantasy => Serif,
        _ => null
    };
}
