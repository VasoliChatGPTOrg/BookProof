namespace BookProof.Core;

public sealed record ProofingDiagnostic( string Path, SourceTextRange Range, string Evidence, OcrArtifact? OcrArtifact = null );

public static class ProofingRun
{
    public static ImmutableArray<ProofingDiagnostic> Inspect( string path, string source, int anchor, int active, string? language, ProofingSettings settings,
        CancellationToken ct = default )
    {
        var findings = new List<ProofingDiagnostic>();
        if ( settings.CheckOcr && settings.OcrProvider == OcrProofingProvider.BuiltIn )
        {
            findings.AddRange( OcrFindings.Read( source, anchor, active, ct )
                .Select( issue => new ProofingDiagnostic( path, issue.Range, issue.Evidence, issue.Artifact ) ) );
        }
        if ( settings.CheckTypography )
        {
            findings.AddRange( SourceTextTransform.PreviewProofingLigatures( source, anchor, active, language, ct ).Changes
                .Select( change => new ProofingDiagnostic( path, new( change.Start, change.Length ),
                    ErrorText.Format( ErrorText.ProofingTextProposal, change.Before, change.After ) ) ) );
        }
        return [ .. findings.OrderBy( item => item.Range.Offset ) ];
    }
}
