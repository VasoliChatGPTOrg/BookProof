namespace Vipl.BookProof.WorkspaceModel;

/// <summary>A project rule for matching diagnostics of one language inside the selected source scope.</summary>
public sealed record ProofingIgnoreRule( OcrArtifact? Artifact, string Text, string? Language, ProofingScopeKind Scope,
    string? Path = null, int? Start = null, int? End = null, ProofingDiagnosticKind Kind = ProofingDiagnosticKind.Typography )
{
    internal static List<ProofingIgnoreRule> Restore( IEnumerable<ProofingIgnoreRule>? rules ) =>
        rules?.Where( rule => !string.IsNullOrWhiteSpace( rule.Text ) && Enum.IsDefined( rule.Scope ) && Enum.IsDefined( rule.Kind ) &&
            ( rule.Artifact is not { } artifact || Enum.IsDefined( artifact ) ) &&
            ( rule.Scope == ProofingScopeKind.Book || !string.IsNullOrWhiteSpace( rule.Path ) ) &&
            ( rule.Scope != ProofingScopeKind.Selection || rule.Start is >= 0 && rule.End > rule.Start ) ).Distinct().ToList() ?? [];
}
