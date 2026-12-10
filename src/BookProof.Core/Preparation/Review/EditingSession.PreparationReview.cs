namespace Vipl.BookProof.Core;

/// <summary>Reviewed preparations over the Revision: a preview that changes nothing, then an explicit apply of chosen changes.</summary>
public sealed partial class EditingSession
{
    /// <summary>
    /// Runs one text normalization (#451) over copies of every content document of the Revision as it stands with its
    /// valid drafts; the Revision, its drafts and the history are left as they were. Smart punctuation follows the
    /// language the package declares for text without its own.
    /// </summary>
    /// <exception cref="BookOperationRefusedException">No Revision is open, a draft is invalid or conflicts, or a document cannot be normalized.</exception>
    public async Task<PreparationPreview<TextNormalizationOptions, TextNormalizationFinding>> PreviewTextNormalizationAsync( TextNormalizationOptions options,
        CancellationToken ct = default )
    {
        ArgumentNullException.ThrowIfNull( options );
        return await PreviewRevisionTransformsAsync( staged => TextNormalization.Preview( this, ContentSources( staged ), options, TextNormalization.BookLanguage( staged.Metadata ), ct ), ct );
    }

    /// <summary>
    /// Runs the enabled OCR heuristics (#452) over copies of the Revision's spine documents as they stand with their valid
    /// drafts, with its other documents as the link sources whose targets every join keeps; the Revision, its drafts and the
    /// history are left as they were. Every heuristic stays off unless <paramref name="options"/> enables it.
    /// </summary>
    /// <exception cref="BookOperationRefusedException">No Revision is open, a draft is invalid or conflicts, or the options cannot run.</exception>
    public async Task<PreparationPreview<OcrHeuristicOptions, HeuristicProposal>> PreviewOcrHeuristicsAsync( OcrHeuristicOptions options, CancellationToken ct = default )
    {
        ArgumentNullException.ThrowIfNull( options );
        return await PreviewRevisionTransformsAsync( staged => OcrHeuristicReview.Preview( this, OcrHeuristicInput.Capture( staged ), options, ct ), ct );
    }

    /// <summary>
    /// Previews the structure settings of the print output (#453) over copies of the Revision's spine documents as they stand
    /// with their valid drafts. Only the print reads the result: the Revision, its drafts, its table of contents and the
    /// history are left as they were, and there is nothing to apply to the book.
    /// </summary>
    /// <exception cref="BookOperationRefusedException">No Revision is open, or a draft is invalid or conflicts.</exception>
    /// <exception cref="InvalidDataException">An expression is refused or reaches a limit; the message names it.</exception>
    public async Task<StructureReviewPreview> PreviewStructureAsync( StructureReviewOptions options, CancellationToken ct = default )
    {
        ArgumentNullException.ThrowIfNull( options );
        return await PreviewRevisionTransformsAsync( staged => StructureReview.Preview( StructureDetection.Capture( staged ), options, ct ), ct );
    }

    /// <summary>
    /// Writes the accepted changes of a reviewed preparation as one undoable step. The preview must come from this session,
    /// and every document it changes must still read as it did, or nothing is written.
    /// </summary>
    /// <returns>The documents written, with their source before and after.</returns>
    /// <exception cref="BookOperationRefusedException">The preview is out of date or from another session.</exception>
    /// <summary>
    /// Writes the accepted proposals of an OCR heuristics review as one undoable step, and gives each accepted entity indent its
    /// <c>text-indent</c> through direct formatting in the same step (#690). Refused like any preparation when out of date.
    /// </summary>
    /// <exception cref="BookOperationRefusedException">The preview is out of date or from another session.</exception>
    public async Task<ImmutableArray<SourceFileTransformation>> ApplyOcrHeuristicsAsync( PreparationPreview<OcrHeuristicOptions, HeuristicProposal> preview,
        IEnumerable<int> accepted, CancellationToken ct = default )
    {
        ArgumentNullException.ThrowIfNull( preview );
        ArgumentNullException.ThrowIfNull( accepted );
        if ( !ReferenceEquals( ( ( ITransformPreview ) preview ).Owner, this ) )
        {
            throw new BookOperationRefusedException( ErrorText.SourceTransformationChanged );
        }

        int[] numbers = [ .. accepted ];
        var files = await Task.Run( () => preview.Accept( numbers, ct ), ct );
        if ( files.IsEmpty )
            return [];

        HeuristicProposal[] proposals = [ .. preview.Changes
            .Where( change => numbers.Contains( change.Number ) )
            .Select( change => change.Finding ) ];
        var profile = Project.Profile;
        await RevisionTransactionAsync( async ( book, token ) =>
        {
            var written = await WriteTransformationsAsync( book, files, profile, token ).ConfigureAwait( false );
            await EntityIndentHeuristic.FormatAsync( written.Book, proposals, profile, token ).ConfigureAwait( false );
            return written;
        },
            ErrorText.SourceTransformationChanged,
            ct );
        return files;
    }

    public Task<ImmutableArray<SourceFileTransformation>> ApplyPreparationAsync<TOptions, TFinding>( PreparationPreview<TOptions, TFinding> preview, IEnumerable<int> accepted,
        CancellationToken ct = default )
    {
        ArgumentNullException.ThrowIfNull( accepted );
        return ApplyAcceptedTransformsAsync( preview, accepted, ct );
    }
}
