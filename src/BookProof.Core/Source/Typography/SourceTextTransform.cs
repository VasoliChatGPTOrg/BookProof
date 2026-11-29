using System.Globalization;
using System.Security;
using System.Text;

namespace BookProof.Core;

public enum TextTransform
{
    SentenceCase, Lowercase, Uppercase, Compose, Decompose, ExpandLigatures
}

/// <summary>Previews edits to author text with exact source offsets and untouched inline markup.</summary>
public static class SourceTextTransform
{
    public static SourceCleanupPreview Preview( string source, int anchor, int active, TextTransform transform, string? fallbackLanguage = null, CancellationToken ct = default )
    {
        SourceStructure.CheckRange( source, anchor, active, ct );
        var ( start, end ) = SourceTextRuns.Bounds( source, anchor, active );
        var groups = TypographyText.Read( source, start, end, "", ct );
        var description = transform switch
        {
            TextTransform.Compose or TextTransform.Decompose => ErrorText.CanonicalNormalizationChange,
            TextTransform.ExpandLigatures => ErrorText.ExpandPresentationLigature,
            _ => ErrorText.TextCaseChange
        };
        var edits = new List<SourceCleanupChange>();
        foreach ( var group in groups )
        {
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
                    TextTransform.ExpandLigatures => original.Length == 1 && original[ 0 ] is >= '\ufb00' and <= '\ufb06' ? original.Normalize( NormalizationForm.FormKC ) : original,
                    _ => throw new ArgumentOutOfRangeException( nameof( transform ) )
                };
                if ( changed != original )
                {
                    var first = true;
                    foreach ( var range in group.Ranges( characters.ElementIndex, original.Length ) )
                    {
                        edits.Add( new( range.Offset, range.Length, source.Substring( range.Offset, range.Length ),
                            first ? SecurityElement.Escape( changed ) : "", description ) );
                        first = false;
                    }
                }
            }
        }
        return SourceCleanupPreview.Apply( source, edits, ct );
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
