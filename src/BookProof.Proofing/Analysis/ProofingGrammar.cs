using System.Text.RegularExpressions;

namespace Vipl.BookProof.Proofing;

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
            var evidence = ErrorText.Format( ProofingText.GrammarAgreement, match.Value, expected );
            findings.Add( group.Diagnostic( path, source, verb.Index, verb.Length, match.Value, evidence, [ expected ], ProofingDiagnosticKind.Grammar ) );
        }
    }
}
