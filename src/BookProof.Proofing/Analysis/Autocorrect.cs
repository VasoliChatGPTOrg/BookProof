using System.Globalization;
using System.Security;
using System.Text;

namespace Vipl.BookProof.Proofing;

/// <summary>Applies language-specific corrections only at an accepted boundary in editable author text.</summary>
public static class Autocorrect
{
    extension( AutocorrectOptions options )
    {
        public bool AcceptsBoundary( string text ) => options.Enabled && text.Length == 1 &&
            ( text[ 0 ] == ' ' || options.IncludePunctuation && text[ 0 ] is '.' or ',' or ';' or ':' or '!' or '?' );

        public SourceCleanupChange? ForTypedBoundary( string text, int caret, string boundary, string? language, IReadOnlyList<AutocorrectRule> rules )
        {
            var start = options.TokenStart( text, caret, boundary );
            if ( start < 0 || LanguageTag.NormalizeOrNull( language ) is not { } tag )
                return null;
            var original = text[ start .. caret ];
            var token = original.Normalize( NormalizationForm.FormC );
            var comparison = options.PreserveCase ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
            var rule = rules.FirstOrDefault( candidate => candidate.Language.Equals( tag, StringComparison.OrdinalIgnoreCase ) &&
                candidate.Source.Equals( token, comparison ) );
            if ( rule is null )
                return null;
            var replacement = options.PreserveCase ? MatchCase( token, rule.Replacement, tag ) : rule.Replacement;
            return replacement == original ? null : new( start, caret - start, original, replacement + boundary, ProofingText.AutocorrectTypedWord );
        }

        public SourceCleanupChange? ForXhtmlBoundary( string source, int caret, string boundary, string? fallback,
            IReadOnlyList<AutocorrectRule> rules )
        {
            var start = options.TokenStart( source, caret, boundary );
            if ( start < 0 )
                return null;
            var token = source[ start .. caret ].Normalize( NormalizationForm.FormC );
            if ( !rules.Any( rule => rule.Source.Equals( token, options.PreserveCase ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal ) ) )
                return null;
            var locale = TypographyText.LanguageAt( source, caret, caret ) ?? fallback;
            var change = options.ForTypedBoundary( source, caret, boundary, locale, rules );
            if ( change is null )
                return null;
            var runs = TypographyText.ReadSelection( source, change.Start, caret, CancellationToken.None );
            return runs.Count == 1 && runs[ 0 ].Text == change.Before
                ? change with
                {
                    After = SecurityElement.Escape( change.After )
                } : null;
        }

        private int TokenStart( string text, int caret, string boundary )
        {
            if ( !options.AcceptsBoundary( boundary ) || caret <= 0 || caret > text.Length || caret < text.Length && WordPart( text[ caret ] ) )
                return - 1;
            var start = caret;
            while ( start > 0 && WordPart( text[ start - 1 ] ) )
            {
                start --;
            }
            return start < caret ? start : - 1;
        }
    }

    private static bool WordPart( char character ) => char.IsLetterOrDigit( character ) || character is '_' or '-' or '\'' or '’' ||
        char.GetUnicodeCategory( character ) is UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark;

    private static string MatchCase( string original, string replacement, string language )
    {
        if ( replacement.Length == 0 || !char.IsUpper( original[ 0 ] ) )
            return replacement;
        TextInfo casing;
        try
        {
            casing = CultureInfo.GetCultureInfo( language ).TextInfo;
        }
        catch ( CultureNotFoundException )
        {
            casing = CultureInfo.InvariantCulture.TextInfo;
        }
        return original.All( character => !char.IsLetter( character ) || char.IsUpper( character ) )
            ? casing.ToUpper( replacement ) : casing.ToUpper( replacement[ 0 ] ) + replacement[ 1 .. ];
    }
}
