using System.Text;

namespace BookProof.Core;

public sealed record ProofingDiagnostic( string Path, SourceTextRange Range, string Evidence, OcrArtifact? OcrArtifact = null,
    string? Language = null, string? MatchText = null );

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
                    ErrorText.Format( ErrorText.ProofingTextProposal, change.Before, change.After ), MatchText: change.Before ) ) );
        }
        if ( findings.Count == 0 )
            return [];
        var ranges = ContentLanguages.Read( path, source, ct );
        var knownLanguage = LanguageTag.NormalizeOrNull( language );
        var rangeIndex = 0;
        return [ .. findings.OrderBy( item => item.Range.Offset ).Select( WithLanguage ) ];

        ProofingDiagnostic WithLanguage( ProofingDiagnostic finding )
        {
            ct.ThrowIfCancellationRequested();
            var offset = finding.Range.Offset;
            while ( rangeIndex < ranges.Length && ranges[ rangeIndex ].Offset + ranges[ rangeIndex ].Length <= offset )
            {
                rangeIndex ++;
            }
            var declared = rangeIndex < ranges.Length && ranges[ rangeIndex ].Offset <= offset ? ranges[ rangeIndex ].Language : null;
            return finding with
            {
                Language = declared is null ? knownLanguage : LanguageTag.NormalizeOrNull( declared ),
                MatchText = ( finding.MatchText ?? finding.Evidence ).Normalize( NormalizationForm.FormC )
            };
        }
    }
}
