namespace Vipl.BookProof.Preparation;

/// <summary>
/// Turns one run of the opt-in OCR heuristics (#452) into a reviewed preparation: each proposal is one numbered change that
/// keeps its rule, confidence and evidence, any subset of them can be accepted because the heuristics never propose
/// overlapping edits, and a document the heuristics could not read is listed as left as written.
/// </summary>
public static class OcrHeuristicReview
{
    /// <summary>The proposals of the enabled heuristics over the documents of <paramref name="input"/>, which stay as they are.</summary>
    /// <exception cref="BookOperationRefusedException">The options cannot run, or the run proposes more changes than one preview lists.</exception>
    public static PreparationPreview<OcrHeuristicOptions, HeuristicProposal> Preview( OcrHeuristicInput input, OcrHeuristicOptions options, CancellationToken ct = default ) =>
        Preview( null, input, options, ct );

    internal static PreparationPreview<OcrHeuristicOptions, HeuristicProposal> Preview( EditingSession? owner, OcrHeuristicInput input, OcrHeuristicOptions options,
        CancellationToken ct )
    {
        ArgumentNullException.ThrowIfNull( input );
        ArgumentNullException.ThrowIfNull( options );
        var result = Analyze( input, options, ct );
        var documents = input.Documents.Select( document => new PreparationDocument( document.Path, document.Source ) );
        var proposed = result.Proposals.Select( proposal => ( proposal.Path, Edits( proposal ), proposal ) );
        var unreadable = result.UnreadableDocuments.Select( path => new PreparationNote( path, "", PreparationText.HeuristicDocumentUnreadable ) );
        return PreparationPreview<OcrHeuristicOptions, HeuristicProposal>.Create( owner, options, documents, proposed, unreadable );
    }

    /// <summary>How many proposals each rule made, in the order the heuristics give way to one another.</summary>
    public static ImmutableArray<( HeuristicRule Rule, int Proposals )> FindingsByRule( PreparationPreview<OcrHeuristicOptions, HeuristicProposal> preview )
    {
        ArgumentNullException.ThrowIfNull( preview );
        return [ .. OcrHeuristics.Precedence
            .Where( preview.Options.Enables )
            .Select( rule => ( rule, preview.Changes.Count( change => change.Finding.Rule == rule ) ) ) ];
    }

    /// <summary>
    /// Runs the heuristics. Issue #452 (off by default; no hidden mutation): options the reviewer typed that cannot run, such as
    /// a scene break replacement that is too long, refuse the preview with their reason instead of failing it.
    /// </summary>
    private static OcrHeuristicResult Analyze( OcrHeuristicInput input, OcrHeuristicOptions options, CancellationToken ct )
    {
        try
        {
            return OcrHeuristics.Analyze( input, options, ct );
        }
        catch ( InvalidDataException refused )
        {
            throw new BookOperationRefusedException( refused.Message );
        }
    }

    private static ImmutableArray<SourceCleanupChange> Edits( HeuristicProposal proposal ) =>
        [ new( proposal.Offset, proposal.Length, proposal.Before, proposal.After, proposal.Description ) ];
}
