namespace Vipl.BookProof.WorkspaceModel;

/// <summary>A project-only exclusion tied to an exact XHTML source range and its surrounding text.</summary>
public sealed record ProofingExclusion( string Path, int Start, int Length, string Fingerprint )
{
    private const int FingerprintLength = 64;

    internal static List<ProofingExclusion> Restore( IEnumerable<ProofingExclusion>? saved ) =>
        saved?.Where( entry => !string.IsNullOrWhiteSpace( entry.Path ) && entry is { Start: >= 0, Length: > 0, Fingerprint.Length: FingerprintLength } ).Distinct().ToList() ?? [];
}
