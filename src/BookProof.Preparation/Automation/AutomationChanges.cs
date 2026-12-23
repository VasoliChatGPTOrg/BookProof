namespace Vipl.BookProof.Preparation;

/// <summary>
/// One change an automation stage proposes, identified by what it does rather than by its number in one run: the stage, the
/// rule, the document, the text before and after, and which occurrence of that same change in the stage it is (#598). The
/// same change proposed again by a later run of the plan has the same identity, so the reviewer's choice follows it.
/// </summary>
public sealed record AutomationChange( int Stage, string RuleId, string Path, string Before, string After, int Occurrence );

/// <summary>
/// The changes one stage of a run proposed and the ones it left out: those the reviewer rejected, and those that build on a
/// rejected change and therefore cannot be written without it.
/// </summary>
internal sealed record AutomationStageChanges( ImmutableArray<AutomationChange> Proposed, ImmutableHashSet<AutomationChange> LeftOut )
{
    internal static AutomationStageChanges None { get; } = new( [], [] );
}

/// <summary>
/// Owner decision of 2026-12-10 on #598, per-change acceptance across chained stages: rejecting a change re-runs the stages
/// after it over the text the accepted changes leave, a later change keeps its choice by identity, a change the re-run no
/// longer proposes is listed, and a newly proposed one starts accepted and is marked new.
/// </summary>
internal static class AutomationChanges
{
    /// <summary>
    /// Reviews and applies one stage's findings. The preview defines what is acceptable; the review excludes rejected
    /// changes and the changes that build on them. Every finding keeps its identity in the reported result.
    /// </summary>
    internal static ( int Changes, ImmutableArray<SourceFileTransformation> Files, AutomationStageChanges Listed ) Review<TFinding>( int stage,
        ITransformPreview preview,
        ImmutableArray<TFinding> findings,
        Func<TFinding, ( string RuleId, string Path, string Before, string After )> describe,
        IReadOnlySet<AutomationChange> rejected,
        CancellationToken ct,
        IEnumerable<int>? acceptable = null )
        where TFinding : ITransformFinding
    {
        var occurrences = new Dictionary<( string, string, string, string ), int>();
        var identities = ImmutableArray.CreateBuilder<AutomationChange>( findings.Length );
        var excluded = new HashSet<int>();
        foreach ( var finding in findings )
        {
            var key = describe( finding );
            var occurrence = occurrences.GetValueOrDefault( key );
            occurrences[ key ] = occurrence + 1;
            var identity = new AutomationChange( stage, key.RuleId, key.Path, key.Before, key.After, occurrence );
            identities.Add( identity );
            if ( rejected.Contains( identity ) || finding.DependsOn.Any( excluded.Contains ) )
            {
                excluded.Add( finding.Number );
            }
        }

        var proposed = identities.MoveToImmutable();
        var changes = new AutomationStageChanges( proposed, [ .. excluded.Select( number => proposed[ number - 1 ] ) ] );
        var files = excluded.Count == 0 ? preview.AcceptAll( ct ) : preview.Accept( Accepted(), ct );
        return ( findings.Length, files, changes );

        IEnumerable<int> Accepted() => ( acceptable ?? findings.Select( finding => finding.Number ) ).Where( number => !excluded.Contains( number ) );
    }
}
