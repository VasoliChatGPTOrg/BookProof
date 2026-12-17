using Vipl.BookProof.Projects.Localization;
using System.Text;
using Vipl.BookProof.Markup;

namespace Vipl.BookProof.Proofing;

public static class ProofingRun
{
    public static ImmutableArray<ProofingDiagnostic> Inspect( string path, string source, int anchor, int active, string? language, ProofingSettings settings,
        ProofingProviders? providers = null, CancellationToken ct = default )
    {
        var findings = new List<ProofingDiagnostic>();
        if ( settings is { CheckOcr: true, OcrProvider: OcrProofingProvider.BuiltIn } )
        {
            findings.AddRange( OcrFindings.Read( source, anchor, active, ct )
                .Select( issue => new ProofingDiagnostic( path, issue.Range, issue.Evidence, issue.Artifact, Suggestion: issue.Suggestion ) ) );
        }
        if ( settings.CheckTypography )
        {
            findings.AddRange( TypographyCheck.Check( source, anchor, active, ct ).Select( change => new ProofingDiagnostic( path,
                new( change.Start, change.Length ),
                ErrorText.Format( ProofingText.TypographyFinding, change.Description, change.Before, change.After ),
                MatchText: change.Before,
                Suggestion: change ) ) );
            findings.AddRange( SourceTextTransform.PreviewProofingLigatures( source, anchor, active, language, ct ).Changes
                .Select( change => new ProofingDiagnostic( path, new( change.Start, change.Length ),
                    ErrorText.Format( ProofingText.ProofingTextProposal, change.Before, change.After ), MatchText: change.Before, Suggestion: change ) ) );
        }
        if ( settings.CheckGrammar || settings.CheckSpelling && providers is not null )
        {
            var fallback = LanguageTag.NormalizeOrNull( language ) ?? "";
            foreach ( var text in TypographyText.ReadSelection( source, anchor, active, ct ) )
            {
                var group = text.Language.Length > 0 ? text : text with
                {
                    Language = fallback
                };
                var tag = group.Language;
                if ( !group.Text.Any( char.IsLetter ) )
                    continue;
                if ( settings.CheckGrammar )
                {
                    if ( tag.Equals( "en", StringComparison.OrdinalIgnoreCase ) || tag.StartsWith( "en-", StringComparison.OrdinalIgnoreCase ) )
                    {
                        ProofingGrammar.Inspect( path, source, group, findings, ct );
                    }
                    else
                    {
                        providers?.GrammarUnsupported.Add( tag );
                    }
                }
                if ( settings.CheckSpelling && providers is not null && providers.Lexicons?.Inspect( path, source, group, findings, ct ) != true )
                {
                    providers.SpellingUnsupported.Add( tag );
                }
            }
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
                Language = finding.Language ?? ( declared is null ? knownLanguage : LanguageTag.NormalizeOrNull( declared ) ),
                MatchText = ( finding.MatchText ?? finding.Evidence ).Normalize( NormalizationForm.FormC )
            };
        }
    }

    public static SourceTextRange ChangedScope( string baseline, string source, CancellationToken ct = default )
    {
        if ( baseline == source )
            return new( 0, source.Length );
        var changed = SourceText.ChangedRange( baseline, source );
        var start = changed.Offset;
        var end = start + changed.Length;
        if ( SourceText.SplitsSurrogate( source, start ) )
        {
            start --;
        }
        if ( SourceText.SplitsSurrogate( source, end ) )
        {
            end ++;
        }
        var parent = SourceStructure.FindBodyElement( source, start, end,
            element => !element.Empty && HtmlGrammar.DesignBlocks.Contains( element.Local ), ct );
        return parent is null ? new( 0, source.Length ) : new( parent.OpenEnd, parent.CloseStart - parent.OpenEnd );
    }

    public static ImmutableArray<SourceFileTransformation> PrepareReplacements( IReadOnlyDictionary<string, string> sources,
        IEnumerable<ProofingDiagnostic> findings, CancellationToken ct = default )
    {
        var files = ImmutableArray.CreateBuilder<SourceFileTransformation>();
        foreach ( var file in findings.GroupBy( finding => finding.Path, StringComparer.Ordinal ) )
        {
            if ( !sources.TryGetValue( file.Key, out var source ) )
            {
                throw new BookOperationRefusedException( ProjectsErrors.SourceTransformationChanged );
            }
            var changes = new List<SourceCleanupChange>();
            var next = 0;
            foreach ( var finding in file.OrderBy( finding => finding.Range.Offset ) )
            {
                ct.ThrowIfCancellationRequested();
                if ( finding.Suggestion is not { } change || change.Start != finding.Range.Offset || change.Length != finding.Range.Length ||
                    change.Start < next || change.Length <= 0 || change.Start > source.Length - change.Length ||
                    !source.AsSpan( change.Start, change.Length ).SequenceEqual( change.Before ) )
                {
                    throw new BookOperationRefusedException( ProjectsErrors.SourceTransformationChanged );
                }
                changes.Add( change );
                next = change.Start + change.Length;
            }
            var preview = SourceCleanupPreview.Apply( source, changes, ct );
            files.Add( new( file.Key, source, preview.After, [ preview ] ) );
        }
        return files.ToImmutable();
    }
}
