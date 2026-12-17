using System.Collections.Frozen;
using System.Globalization;
using System.Security;
using System.Text;
using System.Text.RegularExpressions;
using Vipl.BookProof.Typography.Localization;

namespace Vipl.BookProof.Typography;

public enum TextTransform
{
    SentenceCase, Lowercase, Uppercase, Compose, Decompose, ExpandLigatures
}

/// <summary>Previews edits to author text with exact source offsets and untouched inline markup.</summary>
public static class SourceTextTransform
{
    /// <summary>
    /// Lowercase spellings of letters that keep no ASCII letter when their marks are removed; a capital takes a capital spelling.
    /// </summary>
    private static readonly FrozenDictionary<char, string> AsciiLetterSpellings = new Dictionary<char, string>
    {
        [ 'đ' ] = "dj",
        [ 'ð' ] = "d",
        [ 'æ' ] = "ae",
        [ 'œ' ] = "oe",
        [ 'ø' ] = "o",
        [ 'ł' ] = "l",
        [ 'ß' ] = "ss",
        [ 'þ' ] = "th",
        [ 'ı' ] = "i",
        [ 'ħ' ] = "h",
        [ 'ŧ' ] = "t"
    }.ToFrozenDictionary();

    public static SourceCleanupPreview Preview( string source, int anchor, int active, TextTransform transform, string? fallbackLanguage = null, CancellationToken ct = default )
        => Preview( source, anchor, active, transform, fallbackLanguage, null, ct );

    public static SourceCleanupPreview PreviewProofingLigatures( string source, int anchor, int active, string? bookLanguage, CancellationToken ct = default )
    {
        var documentLanguage = SourceXml.Read( source, ct ).FirstOrDefault( element => element is { Local: HtmlTags.Html, Namespace: XmlNamespaces.Xhtml } )?.Effective;
        var language = LanguageTag.NormalizeOrNull( bookLanguage ) ?? LanguageTag.NormalizeOrNull( documentLanguage ) ?? "";
        return Preview( source, anchor, active, TextTransform.ExpandLigatures, language, language, ct );
    }

    private static SourceCleanupPreview Preview( string source, int anchor, int active, TextTransform transform, string? fallbackLanguage,
        string? proofingLanguage, CancellationToken ct )
    {
        TypographyText.CheckSelection( source, anchor, active, ct );
        var ( start, end ) = SourceTextRuns.Bounds( source, anchor, active );
        var groups = TypographyText.Read( source, start, end, proofingLanguage ?? "", ct );
        var description = transform switch
        {
            TextTransform.Compose or TextTransform.Decompose => TypographyErrors.CanonicalNormalizationChange,
            TextTransform.ExpandLigatures => TypographyErrors.ExpandPresentationLigature,
            _ => TypographyErrors.TextCaseChange
        };
        var edits = new List<SourceCleanupChange>();
        foreach ( var group in groups )
        {
            if ( proofingLanguage == "" && group.Language.Length > 0 )
                continue;
            var culture = Culture( group.Language.Length == 0 ? fallbackLanguage : group.Language );
            var sentenceStart = true;
            var characters = StringInfo.GetTextElementEnumerator( group.Text );
            while ( characters.MoveNext() )
            {
                ct.ThrowIfCancellationRequested();
                var original = characters.GetTextElement();
                var changed = transform switch
                {
                    TextTransform.Lowercase => original.ToLower( culture ),
                    TextTransform.Uppercase => Upper( original, culture ),
                    TextTransform.SentenceCase => Sentence( original, culture, ref sentenceStart ),
                    TextTransform.Compose => original.Normalize( NormalizationForm.FormC ),
                    TextTransform.Decompose => original.Normalize( NormalizationForm.FormD ),
                    TextTransform.ExpandLigatures => original is [ >= '\ufb00' and <= '\ufb06' ] ? original.Normalize( NormalizationForm.FormKC ) : original,
                    _ => throw new ArgumentOutOfRangeException( nameof( transform ) )
                };
                if ( changed != original )
                {
                    Replace( source, group.Ranges( characters.ElementIndex, original.Length ), changed, description, edits );
                }
            }
        }
        return SourceCleanupPreview.Apply( source, edits, ct );
    }

    /// <summary>
    /// Previews the ASCII spelling of the author text between <paramref name="anchor"/> and <paramref name="active"/>, for systems that
    /// accept nothing else. Marks are dropped and letters without an ASCII base are spelled out: đ as dj, Đ as Dj or DJ among capitals,
    /// æ as ae, ß as ss, ø as o, ł as l and þ as th. Every change loses information, so each one carries a warning. A word with a letter that
    /// has no ASCII spelling, such as a Cyrillic word, stays as written and is listed; code, addresses and markup never change.
    /// </summary>
    public static SourceCleanupPreview PreviewAsciiFolding( string source, int anchor, int active, CancellationToken ct = default )
    {
        var review = new TextReview( source );
        foreach ( var group in TypographyText.ReadSelection( source, anchor, active, ct ) )
        {
            var addresses = group.Addresses();
            foreach ( Match word in TypographyText.Words().Matches( group.Text ) )
            {
                ct.ThrowIfCancellationRequested();
                if ( Ascii.IsValid( word.ValueSpan ) || TypographyText.Overlaps( addresses, word.Index, word.Index + word.Length ) )
                    continue;
                if ( TypographyText.SpellGraphemes( group.Text, word.Index, word.Index + word.Length, ( index, length ) => AsciiSpelling( group.Text, index, length ) ) is { } graphemes )
                {
                    review.Change( group, word.Index, word.Length, graphemes, TypographyErrors.AsciiFoldingChange, TypographyErrors.AsciiFoldingLossy );
                }
                else
                {
                    review.Keep( group, word.Index, word.Length, TypographyErrors.AsciiFoldingChange, TypographyErrors.AsciiFoldingNoSpelling );
                }
            }
        }
        return review.Preview( ct );
    }

    /// <summary>The compatibility decomposition of the grapheme without its marks, with letters such as đ spelled out; null when a character has no ASCII form.</summary>
    private static string? AsciiSpelling( string text, int index, int length )
    {
        var spelling = new StringBuilder();
        foreach ( var character in text.Substring( index, length ).Normalize( NormalizationForm.FormKD ) )
        {
            if ( char.IsAscii( character ) )
            {
                spelling.Append( character );
            }
            else if ( AsciiLetterSpellings.TryGetValue( char.ToLowerInvariant( character ), out var letter ) )
            {
                spelling.Append( !char.IsUpper( character ) ? letter
                    : letter.Length == 1 ? letter.ToUpperInvariant()
                    : SerbianScript.CapitalSpelling( letter, text, index, index + length ) );
            }
            else if ( !TypographyText.IsCombiningMark( character ) )
            {
                return null;
            }
        }
        return spelling.ToString();
    }

    public static SourceCleanupPreview PreviewWhitespace( string source, int anchor, int active, Book book, string path, bool includeNonbreaking, CancellationToken ct = default )
    {
        TypographyText.CheckSelection( source, anchor, active, ct );
        var ( start, end ) = SourceTextRuns.Bounds( source, anchor, active );
        using var model = new DesignDocument( source, book, path );
        var edits = new List<SourceCleanupChange>();
        foreach ( var group in TypographyText.Read( source, start, end, "", ct ) )
        {
            for ( var index = 0; index < group.Text.Length; )
            {
                ct.ThrowIfCancellationRequested();
                if ( !NormalizeSpace( group.Text[ index ], includeNonbreaking ) )
                {
                    index ++;
                    continue;
                }
                var first = index ++;
                while ( index < group.Text.Length && NormalizeSpace( group.Text[ index ], includeNonbreaking ) )
                {
                    index ++;
                }
                if ( index - first == 1 && group.Text[ first ] == ' ' )
                    continue;
                var ranges = group.Ranges( first, index - first );
                if ( AnyPreservesWhitespace( model, ranges ) )
                    continue;
                Replace( source, ranges, " ", TypographyErrors.WhitespaceNormalizationChange, edits );
            }
        }
        return SourceCleanupPreview.Apply( source, edits, ct );
    }

    private static bool AnyPreservesWhitespace( DesignDocument model, IEnumerable<SourceTextRange> ranges ) => ranges.Any( range => PreservesWhitespace( model, range.Offset ) );

    private static bool NormalizeSpace( char character, bool includeNonbreaking ) =>
        char.IsWhiteSpace( character ) && ( includeNonbreaking || character is not ( '\u00a0' or '\u202f' or '\u2007' ) );

    private static bool PreservesWhitespace( DesignDocument model, int offset ) =>
        model.ElementAtSourceOffset( offset ) is { } element &&
        DesignDocument.ComputedValue( element, CssProperties.WhiteSpace )?.Trim() is not ( null or "" or "normal" or "nowrap" or "collapse" );

    internal static void Replace( string source, ImmutableArray<SourceTextRange> ranges, string changed, string description, List<SourceCleanupChange> edits )
    {
        var replacement = SecurityElement.Escape( changed );
        foreach ( var range in ranges )
        {
            edits.Add( new( range.Offset, range.Length, source.Substring( range.Offset, range.Length ), replacement, description ) );
            replacement = "";
        }
    }

    private static CultureInfo Culture( string? language )
    {
        try
        {
            return string.IsNullOrEmpty( language ) ? CultureInfo.InvariantCulture : CultureInfo.GetCultureInfo( language );
        }
        catch ( CultureNotFoundException )
        {
            return CultureInfo.InvariantCulture;
        }
    }

    private static string Upper( string original, CultureInfo culture ) =>
        culture.TwoLetterISOLanguageName == "de" ? original.Replace( "ß", "SS", StringComparison.Ordinal ).ToUpper( culture ) : original.ToUpper( culture );

    private static string Sentence( string original, CultureInfo culture, ref bool start )
    {
        if ( original is "." or "?" or "!" )
        {
            start = true;
        }
        if ( !char.IsLetter( original, 0 ) )
            return original;
        var lower = original.ToLower( culture );
        if ( !start )
            return lower;
        start = false;
        return lower switch
        {
            "ǆ" => "ǅ",
            "ǉ" => "ǈ",
            "ǌ" => "ǋ",
            "ß" when culture.TwoLetterISOLanguageName == "de" => "ẞ",
            _ => Upper( lower, culture )
        };
    }
}
