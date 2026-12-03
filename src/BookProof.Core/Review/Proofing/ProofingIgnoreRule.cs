namespace Vipl.BookProof.Core;

/// <summary>A project rule for matching diagnostics of one language inside the selected source scope.</summary>
public sealed record ProofingIgnoreRule( OcrArtifact? Artifact, string Text, string? Language, ProofingScopeKind Scope,
    string? Path = null, int? Start = null, int? End = null, ProofingDiagnosticKind Kind = ProofingDiagnosticKind.Typography )
{
    public bool Matches( ProofingDiagnostic finding ) =>
        Artifact == finding.OcrArtifact && ( Artifact is not null || Kind == finding.Category ) && string.Equals( Text, finding.MatchText, StringComparison.OrdinalIgnoreCase ) &&
        string.Equals( Language, finding.Language, StringComparison.OrdinalIgnoreCase ) &&
        ( Scope == ProofingScopeKind.Book || string.Equals( Path, finding.Path, StringComparison.Ordinal ) ) &&
        ( Scope != ProofingScopeKind.Selection || Start is { } start && End is { } end &&
            finding.Range.Offset >= start && finding.Range.Offset <= end - finding.Range.Length );

    internal static List<ProofingIgnoreRule> Restore( IEnumerable<ProofingIgnoreRule>? rules ) =>
        rules?.Where( rule => rule is not null && !string.IsNullOrWhiteSpace( rule.Text ) && Enum.IsDefined( rule.Scope ) && Enum.IsDefined( rule.Kind ) &&
            ( rule.Artifact is not { } artifact || Enum.IsDefined( artifact ) ) &&
            ( rule.Scope == ProofingScopeKind.Book || !string.IsNullOrWhiteSpace( rule.Path ) ) &&
            ( rule.Scope != ProofingScopeKind.Selection || rule.Start is >= 0 && rule.End > rule.Start ) ).Distinct().ToList() ?? [];
}
