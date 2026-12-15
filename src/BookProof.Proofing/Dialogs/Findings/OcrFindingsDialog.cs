namespace Vipl.BookProof.Proofing;

/// <summary>The OCR artifacts a check found in its scope; it closes with the place of the chosen one.</summary>
public sealed class OcrFindingsDialog( string scope, IReadOnlyList<( string Path, OcrFinding Finding )> findings )
    : FindingNavigationDialog<DocumentLocation>( ProofingText.RibbonOcrErrors,
        scope,
        findings.Count == 0 ? ProofingText.NoOcrFindings : ProofingText.OcrFindingsAreCandidates,
        [ .. findings.Select( item => Row( item.Path, item.Finding ) ) ] )
{
    private static ViewChoice<DocumentLocation> Row( string path, OcrFinding finding )
    {
        var location = new DocumentLocation( BookSide.Revision, path )
        {
            SourceOffset = finding.Range.Offset
        };
        return new( location, ControlsText.Format( ProofingText.OcrEvidenceAt, path, finding.Range.Offset, ArtifactLabel( finding.Artifact ), finding.Evidence ) );
    }

    public static string ArtifactLabel( OcrArtifact artifact ) => artifact switch
    {
        OcrArtifact.LineWrap => ProofingText.PossibleOcrLineWrap,
        OcrArtifact.MixedScript => ProofingText.PossibleOcrLookalike,
        _ => ProofingText.PossibleOcrRepetition
    };
}
