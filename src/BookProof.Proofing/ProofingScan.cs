using Vipl.BookProof.Core;

namespace Vipl.BookProof.Proofing;

/// <summary>Live checks and recounts apply the same exclusions as a full run, only while the excluded text still matches.</summary>
public sealed record ScopedProofingSource( string Path, string Text, int Anchor, int Active, IReadOnlyList<ProofingExclusion> Exclusions )
{
    public IEnumerable<ProofingDiagnostic> Inspect( string? language, ProofingSettings settings, ProofingProviders? providers, CancellationToken ct )
    {
        ct.ThrowIfCancellationRequested();
        var findings = ProofingRun.Inspect( Path, Text, Anchor, Active, language, settings, providers, ct );
        var active = Exclusions.Where( exclusion => exclusion.Path == Path && exclusion.MatchesSource( Text ) ).ToArray();
        return active.Length == 0 ? findings : findings.Where( item => !active.Any( exclusion => exclusion.Intersects( item.Range ) ) );
    }

    public ScopedProofingSource Rebase( SourceFileTransformation? change ) => change is null ? this : this with
    {
        Text = change.After,
        Anchor = change.MapOffset( Anchor ),
        Active = change.MapOffset( Active )
    };
}

/// <summary>Inspect draft snapshots in reading order. The caller owns the lifetime of the progress dialog and the results.</summary>
public sealed class ProofingScan( IReadOnlyList<ScopedProofingSource> sources, string? language )
{
    public List<ProofingDiagnostic> Inspect( ProofingSettings settings, ProofingProviders providers, IProgress<int> progress, CancellationToken ct )
    {
        List<ProofingDiagnostic> findings = [];
        var completed = 0;
        foreach ( var source in sources )
        {
            findings.AddRange( source.Inspect( language, settings, providers, ct ) );
            progress.Report( ++ completed );
        }
        ct.ThrowIfCancellationRequested();
        return findings;
    }

    public IReadOnlyList<( string Path, OcrFinding Finding )> InspectOcr( IReadOnlyCollection<ProofingRuleSetting> disabled,
        IReadOnlyCollection<string> excluded, CancellationToken ct )
    {
        ProofingSettings settings = new( CheckSpelling: false, CheckGrammar: false, CheckTypography: false );
        List<( string Path, OcrFinding Finding )> results = [];
        foreach ( var source in sources )
        {
            foreach ( var finding in source.Inspect( language, settings, null, ct ) )
            {
                if ( finding.OcrArtifact is { } artifact && !disabled.Any( rule => rule.Blocks( finding ) ) &&
                    !ProofingLanguages.Excludes( excluded, finding ) )
                {
                    results.Add( ( finding.Path, new( finding.Range, finding.Evidence, artifact ) ) );
                }
            }
        }
        ct.ThrowIfCancellationRequested();
        return results;
    }

    public IReadOnlyDictionary<string, SourceCleanupPreview> PreviewLigatures( CancellationToken ct ) =>
        sources.ToDictionary( item => item.Path, item => SourceTextTransform.PreviewProofingLigatures( item.Text, item.Anchor, item.Active, language, ct ),
            StringComparer.Ordinal );
}
