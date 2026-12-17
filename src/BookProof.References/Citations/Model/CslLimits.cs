namespace Vipl.BookProof.References;

/// <summary>
/// The bounds of the citation processor. Styles, locales and bibliographic data come from outside the project, so every input and
/// every repeated step of rendering has a named limit; exceeding one refuses the input with a localized error instead of rendering
/// part of it.
/// </summary>
public static class CslLimits
{
    /// <summary>The largest style, in UTF-16 characters. The largest independent styles in the CSL repository are below 300 000.</summary>
    public const int MaximumStyleCharacters = 1_048_576;

    /// <summary>The largest locale file, in UTF-16 characters. The CSL locale files are below 40 000.</summary>
    public const int MaximumLocaleCharacters = 262_144;

    /// <summary>The most elements a style or locale may contain. Large CSL styles contain fewer than 5 000.</summary>
    public const int MaximumElements = 50_000;

    /// <summary>The deepest element nesting a style or locale may use.</summary>
    public const int MaximumElementDepth = 64;

    /// <summary>The longest chain of macros that call macros; a macro that calls itself, directly or not, is refused.</summary>
    public const int MaximumMacroDepth = 32;

    /// <summary>
    /// The most rendering elements one citation, bibliography entry or sort key may evaluate. A style whose macros call other macros
    /// several times can multiply the work exponentially without recursion; this bound refuses such a style.
    /// </summary>
    public const int MaximumRenderSteps = 200_000;

    /// <summary>
    /// The most cites disambiguation may render while it adds names, expands given names and tests the disambiguate condition for
    /// one rendering request. Each step renders only the cites it changes, so realistic bibliographies stay far below this bound;
    /// it refuses data whose many identical cites with long name lists would multiply the work.
    /// </summary>
    public const int MaximumDisambiguationRenders = 250_000;

    /// <summary>The most bibliographic items one rendering request may hold.</summary>
    public const int MaximumItems = 10_000;

    /// <summary>The most cited items all citation clusters of one rendering request may hold together.</summary>
    public const int MaximumCites = 100_000;

    /// <summary>The largest CSL JSON document, in bytes.</summary>
    public const int MaximumItemDataBytes = 16 * 1024 * 1024;

    /// <summary>The deepest JSON nesting a CSL JSON document may use.</summary>
    public const int MaximumItemDataDepth = 32;

    /// <summary>The most findings one style or rendering reports; the rest are counted in a final finding.</summary>
    public const int MaximumFindings = 256;
}
