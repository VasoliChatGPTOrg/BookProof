using Vipl.BookProof.ReviewEngine;

namespace Vipl.BookProof.Review;

/// <summary>
/// Describes each footnote pair as footnote changes: one moved note, with any text change inside it shown on the paired note, a
/// renumbered or moved reference apart from the note, a changed note text, and notes without a pair. Each observation reaches the
/// note, or the running text that holds it, and the reference in both books.
/// </summary>
internal static class FootnoteObservations
{
    private const int MaximumNoteExcerpt = 120;

    /// <summary>Semantic audit rules that footnote observations describe themselves.</summary>
    internal static bool Describes( InspectionRow finding ) => finding.Rule is InspectionRule.FootnoteAdded or InspectionRule.FootnoteRemoved
        or InspectionRule.FootnoteMoved or InspectionRule.FootnoteMovedIntoText or InspectionRule.FootnoteMovedOutOfText
        or InspectionRule.FootnoteLabelChanged or InspectionRule.FootnoteAnchorContextChanged or InspectionRule.FootnoteTextChanged;

    internal static IEnumerable<ComparisonObservation> Read( SemanticInspector.SemanticAudit audit, CancellationToken ct )
    {
        foreach ( var pair in audit.Footnotes )
        {
            ct.ThrowIfCancellationRequested();
            var changes = pair.Changes;
            var moved = changes.HasFlag( FootnoteChange.Moved ) ? ChangeEvidence.FootnoteMoved
                : changes.HasFlag( FootnoteChange.IntoText ) ? ChangeEvidence.FootnoteMovedIntoText
                : changes.HasFlag( FootnoteChange.OutOfText ) ? ChangeEvidence.FootnoteMovedOutOfText
                : ( ChangeEvidence? ) null;
            if ( moved is { } evidence )
            {
                yield return Observation( audit, pair, evidence, NoteExcerpt( pair ) );
            }
            else if ( changes.HasFlag( FootnoteChange.TextChanged ) )
            {
                yield return Observation( audit, pair, ChangeEvidence.FootnoteTextChanged, NoteExcerpt( pair ) );
            }

            if ( changes.HasFlag( FootnoteChange.Missing ) )
            {
                yield return Observation( audit, pair, ChangeEvidence.FootnoteMissing, NoteExcerpt( pair ) );
            }

            if ( changes.HasFlag( FootnoteChange.Added ) )
            {
                yield return Observation( audit, pair, ChangeEvidence.FootnoteAdded, NoteExcerpt( pair ) );
            }

            if ( changes.HasFlag( FootnoteChange.Renumbered ) )
            {
                yield return Observation( audit, pair, ChangeEvidence.FootnoteRenumbered, $"{pair.Original?.Label} → {pair.Revision?.Label}" );
            }

            if ( changes.HasFlag( FootnoteChange.ReferenceMoved ) )
            {
                yield return Observation( audit, pair, ChangeEvidence.FootnoteReferenceMoved, pair.Label );
            }
        }
    }

    /// <summary>The note's label and text; a text that changed shows both versions.</summary>
    private static string NoteExcerpt( FootnotePair pair )
    {
        var original = Clip( pair.Original?.Text );
        var revised = Clip( pair.Revision?.Text );
        var text = pair.Changes.HasFlag( FootnoteChange.TextChanged ) && original.Length > 0 && revised.Length > 0
            ? original + " → " + revised : revised.Length > 0 ? revised : original;
        return pair.Label.Length > 0 ? pair.Label + " · " + text : text;
    }

    private static string Clip( string? text )
    {
        var value = string.Join( ' ', ( text ?? "" ).Split( ( char[]? ) null, StringSplitOptions.RemoveEmptyEntries ) );
        return value.Length <= MaximumNoteExcerpt ? value : value[ .. MaximumNoteExcerpt ] + "…";
    }

    private static ComparisonObservation Observation( SemanticInspector.SemanticAudit audit, FootnotePair pair, ChangeEvidence evidence, string excerpt ) =>
        new( ChangeAspect.Footnote,
            evidence,
            excerpt,
            pair.Original is { } original ? audit.BeforeSource.Element( original.Document, original.Body )
                : pair.OriginalPassage is { } passage ? audit.Before.SourceAt( passage.Start, BookSide.Original ) : null,
            pair.Revision is { } revised ? audit.AfterSource.Element( revised.Document, revised.Body )
                : pair.RevisionPassage is { } inserted ? audit.After.SourceAt( inserted.Start, BookSide.Revision ) : null,
            true )
        {
            OriginalReference = pair.Original is { Reference: { } reference, ReferenceDocument: { } document } ? audit.BeforeSource.Element( document, reference ) : null,
            RevisionReference = pair.Revision is { Reference: { } revisedReference, ReferenceDocument: { } revisedDocument }
                ? audit.AfterSource.Element( revisedDocument, revisedReference ) : null
        };
}
