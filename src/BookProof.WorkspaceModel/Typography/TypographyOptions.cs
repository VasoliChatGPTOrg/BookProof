namespace Vipl.BookProof.WorkspaceModel;

public enum TypographyScope
{
    Selection, CurrentHtml
}

public enum QuoteConvention
{
    LanguageDefault, English, LowHigh, Guillemets
}

/// <summary>How text normalization writes punctuation: as the author wrote it, typographically for the text's language, or as plain ASCII.</summary>
public enum PunctuationStyle
{
    Preserve, Smart, Plain
}

public enum AuthorCharacter
{
    NonbreakingSpace, SoftHyphen
}

public enum TypographyRule
{
    Diacritics, Substitution, SmartQuotes, NonbreakingSpace, SoftHyphen
}

public sealed record OcrSubstitution( string From, string To );

/// <summary>Explicit corrections for one preview; no option runs while typing or changes the book language.</summary>
public sealed record TypographyOptions
{
    public TypographyScope Scope { get; init; } = TypographyScope.Selection;
    public string Language { get; init; } = "";
    public bool SmartQuotes { get; init; }
    public QuoteConvention Quotes { get; init; } = QuoteConvention.LanguageDefault;
    public bool BindWords { get; init; }
    public ImmutableArray<string> NonbreakingWords { get; init; } = [];
    public bool RemoveSoftHyphens { get; init; }
    public bool NormalizeDiacritics { get; init; }
    public ImmutableArray<OcrSubstitution> Substitutions { get; init; } = [];
}
