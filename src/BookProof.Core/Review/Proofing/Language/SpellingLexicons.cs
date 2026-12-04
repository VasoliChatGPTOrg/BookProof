using System.Text;
using System.Text.RegularExpressions;

namespace Vipl.BookProof.Core;

public sealed partial class SpellingLexicons
{
    /// <summary>The terms are read twice, for the set and for the length index, so they arrive materialized.</summary>
    private sealed class Lexicon( IReadOnlyCollection<string> terms )
    {
        internal HashSet<string> Terms { get; } = new( terms, StringComparer.OrdinalIgnoreCase );
        internal ILookup<int, string> ByLength { get; } = terms.Where( IsSingleWord ).Order( StringComparer.Ordinal ).ToLookup( term => term.Length );
    }

    private readonly Dictionary<string, Lexicon> _languages;
    private const int LongestSuggestedWord = 48;

    /// <summary>The most replacements one unknown word offers; the panel lists them for the reader to choose from.</summary>
    public const int MaximumSuggestions = 5;

    public SpellingLexicons( IEnumerable<ProofingDictionaryImport> dictionaries ) =>
        _languages = dictionaries.GroupBy( item => item.Language, StringComparer.OrdinalIgnoreCase ).ToDictionary( group => group.Key,
            group => new Lexicon( DistinctTerms( group ) ),
            StringComparer.OrdinalIgnoreCase );

    /// <summary>A language's terms from all of its imported dictionaries, each once regardless of case.</summary>
    private static string[] DistinctTerms( IEnumerable<ProofingDictionaryImport> imports ) => imports
        .SelectMany( item => item.Terms.Select( term => term.Text ) )
        .Distinct( StringComparer.OrdinalIgnoreCase )
        .ToArray();

    [ GeneratedRegex( @"[\p{L}\p{M}\p{N}_]+(?:['’][\p{L}\p{M}\p{N}_]+)*", RegexOptions.CultureInvariant ) ]
    private static partial Regex Words();

    private static bool IsSingleWord( string value ) => Words().Match( value ).Length == value.Length;

    internal bool Inspect( string path, string source, TypographyText group, List<ProofingDiagnostic> findings, CancellationToken ct )
    {
        if ( Find( group.Language ) is not { } lexicon )
            return false;
        var suggestions = new Dictionary<string, string[]>( StringComparer.Ordinal );
        foreach ( Match match in Words().Matches( group.Text ) )
        {
            ct.ThrowIfCancellationRequested();
            var word = match.Value.Normalize( NormalizationForm.FormC );
            if ( !word.Any( char.IsLetter ) || word.Any( character => char.IsDigit( character ) || character == '_' ) ||
                word.Where( char.IsLetter ).Select( ScriptDiagnostics.Of ).Distinct().Skip( 1 ).Any() || lexicon.Terms.Contains( word ) )
                continue;

            if ( !suggestions.TryGetValue( word, out var proposed ) )
            {
                proposed = Suggest( lexicon, word, ct );
                suggestions.Add( word, proposed );
            }
            var evidence = ErrorText.Format( ErrorText.SpellingUnknownWord, word );
            findings.Add( group.Diagnostic( path, source, match.Index, match.Length, word, evidence, proposed, ProofingDiagnosticKind.Spelling ) );
        }
        return true;
    }

    private Lexicon? Find( string language )
    {
        while ( true )
        {
            if ( _languages.TryGetValue( language, out var lexicon ) )
                return lexicon;
            var separator = language.LastIndexOf( '-' );
            if ( separator < 0 )
                return null;
            language = language[ .. separator ];
        }
    }

    /// <summary>
    /// The lexicon's words one edit away, in the casing of the unknown word: those of its length first, then shorter and longer
    /// ones, at most <see cref="MaximumSuggestions"/>.
    /// </summary>
    private static string[] Suggest( Lexicon lexicon, string word, CancellationToken ct )
    {
        if ( word.Length > LongestSuggestedWord )
            return [];
        var normalized = word.ToUpperInvariant();
        var suggestions = new List<string>( MaximumSuggestions );
        foreach ( var length in new[]
        {
            word.Length, word.Length - 1, word.Length + 1
        } )
        {
            foreach ( var candidate in lexicon.ByLength[ length ] )
            {
                ct.ThrowIfCancellationRequested();
                if ( !OneEditAway( normalized, candidate.ToUpperInvariant() ) )
                    continue;
                var cased = InCasingOf( word, candidate );
                if ( !suggestions.Contains( cased, StringComparer.Ordinal ) )
                {
                    suggestions.Add( cased );
                }
                if ( suggestions.Count == MaximumSuggestions )
                    return [ .. suggestions ];
            }
        }
        return [ .. suggestions ];
    }

    private static string InCasingOf( string word, string candidate ) =>
        word.All( character => !char.IsLetter( character ) || char.IsUpper( character ) ) ? candidate.ToUpperInvariant()
            : char.IsUpper( word[ 0 ] ) ? char.ToUpperInvariant( candidate[ 0 ] ) + candidate[ 1 .. ] : candidate;

    private static bool OneEditAway( ReadOnlySpan<char> left, ReadOnlySpan<char> right )
    {
        var prefix = left.CommonPrefixLength( right );
        left = left[ prefix .. ];
        right = right[ prefix .. ];
        if ( left.Length > right.Length )
            return left[ 1 .. ].SequenceEqual( right );
        if ( left.Length < right.Length )
            return left.SequenceEqual( right[ 1 .. ] );
        return left.Length > 0 && ( left[ 1 .. ].SequenceEqual( right[ 1 .. ] ) ||
            left.Length > 1 && left[ 0 ] == right[ 1 ] && left[ 1 ] == right[ 0 ] && left[ 2 .. ].SequenceEqual( right[ 2 .. ] ) );
    }
}
