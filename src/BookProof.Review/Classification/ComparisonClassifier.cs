using Vipl.BookProof.ReviewEngine;

namespace Vipl.BookProof.Review;

/// <summary>Describes observable differences separately from the editable text-hunk queue.</summary>
public static class ComparisonClassifier
{
    private const int MaximumExcerptCharacters = 180;

    /// <summary>Captures immutable inputs on the caller's thread and analyzes privately restored books on a worker.</summary>
    public static Task<ComparisonDetails> DescribeAsync( Comparison comparison, CancellationToken ct = default )
    {
        var original = BookSnapshot.Capture( comparison.Before.Book, ct );
        var revision = BookSnapshot.Capture( comparison.After.Book, ct );
        var options = comparison.Options;
        return Task.Run( async () =>
        {
            var before = await original.RestoreAsync( ct ).ConfigureAwait( false );
            var after = await revision.RestoreAsync( ct ).ConfigureAwait( false );
            return Classify( ComparisonEngine.Compare( before, after, options, ct ), ct );
        },
            ct );
    }

    /// <summary>Classifies the observable differences of <paramref name="comparison"/> on the calling thread, reading its books as they are.</summary>
    public static ComparisonDetails Classify( Comparison comparison, CancellationToken ct = default )
    {
        var observations = ImmutableArray.CreateBuilder<ComparisonObservation>();
        foreach ( var change in comparison.Changes )
        {
            ct.ThrowIfCancellationRequested();
            var assessment = comparison.AssessmentOf( change );
            observations.Add( new( assessment.Aspect,
                assessment.Evidence,
                Excerpt( change.BeforeText ) + " → " + Excerpt( change.AfterText ),
                comparison.Before.SourceAt( change.BeforeStart, BookSide.Original ),
                comparison.After.SourceAt( change.AfterStart, BookSide.Revision ),
                assessment.Suggested ) );
        }

        observations.AddRange( new MatchedStructure( comparison, ct ).Read() );
        observations.AddRange( ComparedStyles.Read( comparison, ct ) );
        var audit = SemanticInspector.Audit( comparison.Before.Book, comparison.After.Book, ct );
        observations.AddRange( FootnoteObservations.Read( audit, ct ) );
        foreach ( var finding in audit.Rows )
        {
            ct.ThrowIfCancellationRequested();
            if ( finding.Severity == InspectionRow.InformationSeverity || FootnoteObservations.Describes( finding ) )
                continue;
            var pageBreak = PageBreakEvidence( finding );
            observations.Add( new( pageBreak is null ? ChangeAspect.Semantic : ChangeAspect.PageBreak,
                pageBreak ?? ChangeEvidence.SemanticFinding,
                finding.Value,
                finding.Source?.Side == BookSide.Original ? finding.Source : null,
                finding.Source?.Side == BookSide.Revision ? finding.Source : null,
                true,
                finding ) );
        }

        ct.ThrowIfCancellationRequested();
        return new( comparison.Options, observations.ToImmutable() );
    }

    /// <summary>Printed page marker findings are page break changes of their own kind; other audit findings stay semantic.</summary>
    private static ChangeEvidence? PageBreakEvidence( InspectionRow finding ) => finding.Rule switch
    {
        InspectionRule.PageMarkerRemoved => ChangeEvidence.PageBreakMissing,
        InspectionRule.PageMarkerAdded => ChangeEvidence.PageBreakAdded,
        InspectionRule.PageLabelChanged => ChangeEvidence.PageBreakRelabeled,
        InspectionRule.PageContextChanged => ChangeEvidence.PageBreakMoved,
        _ => null
    };

    private static string Excerpt( string value )
    {
        if ( value.Length <= MaximumExcerptCharacters )
            return value;
        var length = char.IsHighSurrogate( value[ MaximumExcerptCharacters - 1 ] ) ? MaximumExcerptCharacters - 1 : MaximumExcerptCharacters;
        return value[ .. length ] + "…";
    }
}
