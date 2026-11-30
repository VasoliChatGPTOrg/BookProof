using System.Text.RegularExpressions;

namespace BookProof.Core;

internal static partial class ProofingGrammar
{
    [ GeneratedRegex( @"(?<![\p{L}\p{M}\p{N}_'’])(?<subject>i|you|he|she|it|we|they)[ \t]+(?<verb>am|is|are)(?![\p{L}\p{M}\p{N}_'’])",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant ) ]
    private static partial Regex Agreement();

    internal static void Inspect( string path, string source, TypographyText group, List<ProofingDiagnostic> findings, CancellationToken ct )
    {
        foreach ( Match match in Agreement().Matches( group.Text ) )
        {
            ct.ThrowIfCancellationRequested();
            var verb = match.Groups[ "verb" ];
            var expected = match.Groups[ "subject" ].Value.ToLowerInvariant() switch
            {
                "i" => "am",
                "he" or "she" or "it" => "is",
                _ => "are"
            };
            if ( verb.Value.Equals( expected, StringComparison.OrdinalIgnoreCase ) )
                continue;
            if ( verb.Value.All( char.IsUpper ) )
            {
                expected = expected.ToUpperInvariant();
            }
            else if ( char.IsUpper( verb.Value[ 0 ] ) )
            {
                expected = char.ToUpperInvariant( expected[ 0 ] ) + expected[ 1 .. ];
            }
            var ranges = group.Ranges( verb.Index, verb.Length );
            var start = ranges[ 0 ].Offset;
            var range = new SourceTextRange( start, ranges[ ^ 1 ].Offset + ranges[ ^ 1 ].Length - start );
            var evidence = ErrorText.Format( ErrorText.GrammarAgreement, match.Value, expected );
            var suggestion = ranges.Length == 1 ? new SourceCleanupChange( start, range.Length, source.Substring( start, range.Length ), expected, evidence ) : null;
            findings.Add( new( path, range, evidence, Language: group.Language, MatchText: match.Value, Suggestion: suggestion,
                Kind: ProofingDiagnosticKind.Grammar ) );
        }
    }
}
