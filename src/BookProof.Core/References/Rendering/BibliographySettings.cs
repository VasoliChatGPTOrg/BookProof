namespace Vipl.BookProof.Core;

/// <summary>Where Insert bibliography places the generated bibliography.</summary>
public enum BibliographyPlacement
{
    /// <summary>At the caret of the editable revision document, as a draft edit of that document.</summary>
    Caret = 1,

    /// <summary>After the last block of the last spine document.</summary>
    EndOfBook,

    /// <summary>In a new XHTML document added at the end of the spine.</summary>
    OwnDocument
}

/// <summary>
/// The project's bibliography settings (#392), kept in the citation library beside the style and locale: the heading text and level
/// a generated bibliography is written with, and where Insert bibliography places it. Refresh writes the saved heading into the
/// generated section; it never moves the section.
/// </summary>
public sealed record BibliographySettings( string Heading, int HeadingLevel = BibliographySettings.DefaultHeadingLevel,
    BibliographyPlacement Placement = BibliographyPlacement.Caret )
{
    /// <summary>The heading level of a bibliography written without saved settings, as #393 generated it.</summary>
    public const int DefaultHeadingLevel = 2;

    public const int MinimumHeadingLevel = 1;

    /// <summary>The deepest HTML heading level.</summary>
    public static int MaximumHeadingLevel => HtmlGrammar.Headings.Length;

    /// <summary>The heading element name for <see cref="HeadingLevel"/>.</summary>
    internal string HeadingTag => TagFor( HeadingLevel );

    /// <summary>The heading element name of a level from <see cref="MinimumHeadingLevel"/> to <see cref="MaximumHeadingLevel"/>.</summary>
    public static string TagFor( int level ) => HtmlGrammar.Headings[ level - MinimumHeadingLevel ];

    /// <summary>A heading that is not blank and within the generation limit, a level from h1 to h6 and a known placement.</summary>
    internal bool IsValid => !string.IsNullOrWhiteSpace( Heading ) && Heading.Trim().Length <= BibliographyGeneration.MaximumHeadingLength &&
        HeadingLevel >= MinimumHeadingLevel && HeadingLevel <= MaximumHeadingLevel && Enum.IsDefined( Placement );

    internal long HistoryBytes => CitationLibrary.TextBytes( Heading ) + sizeof( int ) * 2;
}
