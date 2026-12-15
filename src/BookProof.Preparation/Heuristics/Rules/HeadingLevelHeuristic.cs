namespace Vipl.BookProof.Preparation;

/// <summary>
/// Repairs skipped heading levels across the book in reading order: a heading more than one level below the heading it falls
/// under, such as an <c>h3</c> right under an <c>h1</c>, becomes one level below that heading, and the headings under it follow,
/// so the outline keeps its shape without gaps. A heading is never raised above its written level, the first heading of the book
/// keeps its level, and the element keeps its ID, attributes and content, so links and the navigation still reach it.
/// </summary>
/// <remarks>
/// Each content document is often written on its own, so a skip that only appears between two documents is weaker evidence than
/// one inside a document and lowers the confidence. Only running-text headings count; headings in navigation, notes, asides,
/// figures or quotations keep their levels and do not open a level for the headings after them.
/// </remarks>
internal static class HeadingLevelHeuristic
{
    /// <summary>One heading whose written level skips past the heading it falls under, and the level that closes the gap.</summary>
    internal sealed record Repair( int Written, int Repaired, int ParentWritten, bool AcrossDocuments );

    /// <summary>The repairs of the whole book by document path and heading start, from its running-text headings in reading order.</summary>
    internal static IReadOnlyDictionary<( string Path, int Start ), Repair> Plan( IReadOnlyList<HeuristicDocumentModel> documents, CancellationToken ct )
    {
        var repairs = new Dictionary<( string Path, int Start ), Repair>();
        var open = new Stack<( int Written, int Repaired, string Path )>();
        foreach ( var document in documents )
        {
            foreach ( var block in document.Blocks )
            {
                ct.ThrowIfCancellationRequested();
                if ( Level( block ) is not ( > 0 and var written ) )
                    continue;

                while ( open.Count > 0 && open.Peek().Written >= written )
                {
                    open.Pop();
                }

                var repaired = open.TryPeek( out var parent ) ? Math.Min( written, parent.Repaired + 1 ) : written;
                if ( repaired < written )
                {
                    repairs.Add( ( document.Path, block.Element.Start ), new( written, repaired, parent.Written, parent.Path != document.Path ) );
                }

                open.Push( ( written, repaired, document.Path ) );
            }
        }

        return repairs;
    }

    internal static IEnumerable<HeuristicProposal> Propose( HeuristicDocumentModel document, IReadOnlyDictionary<( string Path, int Start ), Repair> plan,
        CancellationToken ct )
    {
        foreach ( var block in document.Blocks )
        {
            ct.ThrowIfCancellationRequested();
            if ( !plan.TryGetValue( ( document.Path, block.Element.Start ), out var repair ) )
                continue;

            List<HeuristicEvidence> evidence = [ new( HeuristicEvidenceKind.SkippedHeadingLevel, true, "", repair.Written, repair.ParentWritten ) ];
            if ( repair.AcrossDocuments )
            {
                evidence.Add( new( HeuristicEvidenceKind.SkipAcrossDocuments, false ) );
            }

            yield return HeuristicMarkup.HeadingProposal( HeuristicRule.RenumberHeadings, HeuristicAction.RenumberHeading, document, block, repair.Repaired, evidence );
        }
    }

    /// <summary>The written level of a running-text heading, or 0 for any other block.</summary>
    private static int Level( HeuristicTextBlock block ) => block.RunningText ? HtmlGrammar.Headings.IndexOf( block.Element.Local ) + 1 : 0;
}
