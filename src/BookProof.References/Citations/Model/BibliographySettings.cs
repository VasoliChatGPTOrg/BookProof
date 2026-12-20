using System.Xml;
using Vipl.BookProof.References.Localization;

namespace Vipl.BookProof.References;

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
/// a generated bibliography is written with, where Insert bibliography places it, and the extra records the reader includes (#393).
/// Refresh uses the saved settings without moving the generated section.
/// </summary>
public sealed record BibliographySettings( string Heading, int HeadingLevel = BibliographySettings.DefaultHeadingLevel,
    BibliographyPlacement Placement = BibliographyPlacement.Caret )
{
    /// <summary>The longest heading a generated bibliography accepts.</summary>
    public const int MaximumHeadingLength = 200;

    /// <summary>Project records the reader wants in the bibliography even when the revision does not cite them.</summary>
    public ImmutableArray<BibliographicKey> AdditionalItems { get; init; } = [];

    /// <summary>The heading level of a bibliography written without saved settings, as #393 generated it.</summary>
    public const int DefaultHeadingLevel = 2;

    public const int MinimumHeadingLevel = 1;

    /// <summary>The deepest HTML heading level.</summary>
    public static int MaximumHeadingLevel => HtmlGrammar.Headings.Length;

    /// <summary>The heading element name for <see cref="HeadingLevel"/>.</summary>
    public string HeadingTag => TagFor( HeadingLevel );

    /// <summary>The heading element name of a level from <see cref="MinimumHeadingLevel"/> to <see cref="MaximumHeadingLevel"/>.</summary>
    public static string TagFor( int level ) => HtmlGrammar.Headings[ level - MinimumHeadingLevel ];

    /// <summary>The localized reason a heading cannot be written as XHTML text, or null when it can be used.</summary>
    public static string? HeadingProblem( string? heading )
    {
        if ( heading?.Trim() is not { Length: > 0 and <= MaximumHeadingLength } trimmed )
            return ErrorText.Format( ReferencesErrors.BibliographyHeadingInvalid, MaximumHeadingLength );
        try
        {
            XmlConvert.VerifyXmlChars( trimmed );
            return null;
        }
        catch ( XmlException )
        {
            return ReferencesErrors.BibliographyHeadingInvalidCharacters;
        }
    }

    public static string ValidHeading( string heading ) => HeadingProblem( heading ) is { } problem
        ? throw new BookOperationRefusedException( problem )
        : heading.Trim();

    /// <summary>A heading that can be written as XHTML text, a level from h1 to h6 and a known placement.</summary>
    internal bool IsValid => HeadingProblem( Heading ) is null &&
        HeadingLevel >= MinimumHeadingLevel && HeadingLevel <= MaximumHeadingLevel && Enum.IsDefined( Placement ) &&
        !AdditionalItems.IsDefault && AdditionalItems.All( key => key is { IsValid: true } ) &&
        AdditionalItems.Distinct().Count() == AdditionalItems.Length;

    public bool Equals( BibliographySettings? other ) => other is not null && Heading == other.Heading && HeadingLevel == other.HeadingLevel &&
        Placement == other.Placement && ContentEquality.Same( AdditionalItems, other.AdditionalItems );

    public override int GetHashCode() => HashCode.Combine( Heading, HeadingLevel, Placement, ContentEquality.Hash( AdditionalItems ) );

    internal long HistoryBytes => CitationLibrary.TextBytes( Heading ) + sizeof( int ) * 2 + AdditionalItems.Sum( key => key.HistoryBytes );
}
