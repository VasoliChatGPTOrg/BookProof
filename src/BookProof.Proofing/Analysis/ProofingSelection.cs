namespace Vipl.BookProof.Proofing;

/// <summary>Captures the selected dictionary term and the language inherited by the author text.</summary>
public static class ProofingSelection
{
    public static ( string Text, string Language ) CaptureSelection( string source, int anchor, int active, string? fallbackLanguage, CancellationToken ct = default )
    {
        var groups = TypographyText.ReadSelection( source, anchor, active, ct );
        if ( anchor == active || groups.Count != 1 || string.IsNullOrWhiteSpace( groups[ 0 ].Text ) )
        {
            throw new InvalidDataException( ProofingText.SelectOneProofingTerm );
        }
        var group = groups[ 0 ];
        var language = group.Language.Length == 0 ? LanguageTag.NormalizeOrNull( fallbackLanguage ) ?? "" : group.Language;
        return ( group.Text.Trim(), language );
    }
}
