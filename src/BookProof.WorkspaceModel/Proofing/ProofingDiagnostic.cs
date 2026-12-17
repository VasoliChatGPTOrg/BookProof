using Vipl.BookProof.WorkspaceModel.Localization;

namespace Vipl.BookProof.WorkspaceModel;

public enum ProofingDiagnosticKind
{
    Typography, Ocr, Grammar, Spelling
}

public sealed record ProofingDiagnostic( string Path, SourceTextRange Range, string Evidence, OcrArtifact? OcrArtifact = null,
    string? Language = null, string? MatchText = null, SourceCleanupChange? Suggestion = null, ProofingDiagnosticKind Kind = ProofingDiagnosticKind.Typography )
{
    public ProofingDiagnosticKind Category => OcrArtifact is null ? Kind : ProofingDiagnosticKind.Ocr;

    /// <summary>Further replacements a provider offers after <see cref="Suggestion"/>, the likelier first; empty when it offers one.</summary>
    public ImmutableArray<string> Alternatives { get; init; } = [];

    /// <summary>Every replacement on offer, the suggestion first; empty when the finding has no suggestion.</summary>
    public ImmutableArray<string> Replacements => Suggestion is not null ? [ Suggestion.After, .. Alternatives ] : [];

    /// <summary>This finding with one of the replacements it offers as the suggestion to apply; the others stay its alternatives.</summary>
    public ProofingDiagnostic WithReplacement( string replacement )
    {
        if ( Suggestion is null || !Replacements.Contains( replacement, StringComparer.Ordinal ) )
        {
            throw new ArgumentException( WorkspaceModelErrors.ProofingReplacementNotOffered, nameof( replacement ) );
        }
        return this with
        {
            Suggestion = Suggestion with
            {
                After = replacement
            },
            Alternatives = [ .. Replacements.Where( item => item != replacement ) ]
        };
    }

    // A finding found again by another check equals the earlier one, so its alternatives compare by content.
    public bool Equals( ProofingDiagnostic? other ) => other is not null && Path == other.Path && Range == other.Range && Evidence == other.Evidence &&
        OcrArtifact == other.OcrArtifact && Language == other.Language && MatchText == other.MatchText && Suggestion == other.Suggestion && Kind == other.Kind &&
        ContentEquality.Same( Alternatives, other.Alternatives );

    public override int GetHashCode() =>
        HashCode.Combine( HashCode.Combine( Path, Range, Evidence, OcrArtifact, Language, MatchText, Suggestion, Kind ), ContentEquality.Hash( Alternatives ) );
}
