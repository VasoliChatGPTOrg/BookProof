namespace Vipl.BookProof.App.Dialogs.Typography;

internal sealed class OcrFindingsDialog : FindingNavigationDialog<DocumentLocation>
{
    internal OcrFindingsDialog( string scope, IReadOnlyList<( string Path, OcrFinding Finding )> findings )
        : base( UiText.RibbonOcrErrors,
            scope,
            findings.Count == 0 ? UiText.NoOcrFindings : UiText.OcrFindingsAreCandidates,
            findings.Select( item => Row( item.Path, item.Finding ) ).ToArray() )
    {
    }

    private static ViewChoice<DocumentLocation> Row( string path, OcrFinding finding )
    {
        var location = new DocumentLocation( BookSide.Revision, path )
        {
            SourceOffset = finding.Range.Offset
        };
        return new( location, UiText.Format( UiText.OcrEvidenceAt, path, finding.Range.Offset, ArtifactLabel( finding.Artifact ), finding.Evidence ) );
    }

    internal static string ArtifactLabel( OcrArtifact artifact ) => artifact switch
    {
        OcrArtifact.LineWrap => UiText.PossibleOcrLineWrap,
        OcrArtifact.MixedScript => UiText.PossibleOcrLookalike,
        _ => UiText.PossibleOcrRepetition
    };
}
