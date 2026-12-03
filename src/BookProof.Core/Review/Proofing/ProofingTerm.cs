using System.Text;

namespace Vipl.BookProof.Core;

public sealed record ProofingTerm( string Language, string Text )
{
    private const int MaximumTermCharacters = 256;

    public static ProofingTerm Create( string language, string text )
    {
        var term = text.Trim().Normalize( NormalizationForm.FormC );
        if ( term.Length == 0 || term.Length > MaximumTermCharacters || term.Any( char.IsControl ) || !term.Any( char.IsLetter ) )
        {
            throw new InvalidDataException( ErrorText.InvalidProofingTerm );
        }
        return new( LanguageTag.Normalize( language.Trim() ), term );
    }

    public static ( string Text, string Language ) CaptureSelection( string source, int anchor, int active, string? fallbackLanguage, CancellationToken ct = default )
    {
        var groups = TypographyText.ReadSelection( source, anchor, active, ct );
        if ( anchor == active || groups.Count != 1 || string.IsNullOrWhiteSpace( groups[ 0 ].Text ) )
        {
            throw new InvalidDataException( ErrorText.SelectOneProofingTerm );
        }
        var group = groups[ 0 ];
        var language = group.Language.Length == 0 ? LanguageTag.NormalizeOrNull( fallbackLanguage ) ?? "" : group.Language;
        return ( group.Text.Trim(), language );
    }

    public bool SameAs( ProofingTerm other ) => string.Equals( Language, other.Language, StringComparison.OrdinalIgnoreCase ) &&
        string.Equals( Text, other.Text, StringComparison.OrdinalIgnoreCase );

    public bool Accepts( ProofingDiagnostic finding ) => ( finding.OcrArtifact == OcrArtifact.MixedScript || finding.Category == ProofingDiagnosticKind.Spelling ) &&
        string.Equals( Language, finding.Language, StringComparison.OrdinalIgnoreCase ) &&
        string.Equals( Text, finding.MatchText, StringComparison.OrdinalIgnoreCase );

    public static List<ProofingTerm> Restore( IEnumerable<ProofingTerm>? terms )
    {
        var valid = new List<ProofingTerm>();
        foreach ( var entry in terms ?? [] )
        {
            if ( entry is not { Language: { } language, Text: { } text } )
                continue;
            try
            {
                var term = Create( language, text );
                if ( !valid.Any( term.SameAs ) )
                {
                    valid.Add( term );
                }
            }
            catch ( InvalidDataException )
            {
                // Old or manually edited settings may contain invalid entries alongside valid terms.
            }
        }
        return valid;
    }
}
