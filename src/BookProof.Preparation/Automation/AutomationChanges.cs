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
    /// The identities of a stage's numbered findings, each with the numbers of the earlier findings it builds on, and the
    /// numbers to accept: every acceptable finding except the rejected ones and those that build on them.
    /// </summary>
    internal static ( AutomationStageChanges Changes, ImmutableArray<int> Accepted ) Select( int stage,
        IReadOnlyList<( int Number, string RuleId, string Path, string Before, string After, ImmutableArray<int> DependsOn )> findings,
        IEnumerable<int> acceptable,
        IReadOnlySet<AutomationChange> rejected )
    {
        var occurrences = new Dictionary<( string, string, string, string ), int>();
        var identities = new Dictionary<int, AutomationChange>();
        foreach ( var finding in findings )
        {
            var key = ( finding.RuleId, finding.Path, finding.Before, finding.After );
            var occurrence = occurrences.GetValueOrDefault( key );
            occurrences[ key ] = occurrence + 1;
            identities[ finding.Number ] = new( stage, finding.RuleId, finding.Path, finding.Before, finding.After, occurrence );
        }

        var excluded = identities
            .Where( entry => rejected.Contains( entry.Value ) )
            .Select( entry => entry.Key )
            .ToHashSet();
        foreach ( var finding in findings )
        {
            if ( finding.DependsOn.Any( excluded.Contains ) )
            {
                excluded.Add( finding.Number );
            }
        }

        var changes = new AutomationStageChanges( [ .. findings.Select( finding => identities[ finding.Number ] ) ],
            [ .. excluded.Select( number => identities[ number ] ) ] );
        return ( changes, [ .. acceptable.Where( number => !excluded.Contains( number ) ) ] );
    }
}
