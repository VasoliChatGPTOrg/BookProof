namespace Vipl.BookProof.Core;

/// <summary>Moves of elements within documents of the Revision (#601): a dry run that changes nothing, then an explicit apply.</summary>
public sealed partial class EditingSession
{
    /// <summary>Plans the move over copies of every content document of the Revision as it stands with its valid drafts.</summary>
    /// <exception cref="BookOperationRefusedException">No Revision is open, a draft is invalid or conflicts, or a selector cannot be read.</exception>
    public async Task<HtmlMovePreview> PreviewHtmlMoveAsync( HtmlMoveRule rule, CancellationToken ct = default )
    {
        ArgumentNullException.ThrowIfNull( rule );
        return await PreviewRevisionTransformsAsync( staged => HtmlMovePipeline.Run( rule, ContentSources( staged ), this, ct ), ct );
    }

    /// <summary>
    /// Writes a planned move as one undoable step. The plan must come from this session, no document may refuse it, and every
    /// document it changes must still read as it did, or nothing is written.
    /// </summary>
    /// <exception cref="BookOperationRefusedException">The plan is refused, out of date or from another session.</exception>
    public Task ApplyHtmlMoveAsync( HtmlMovePreview preview, CancellationToken ct = default )
    {
        ArgumentNullException.ThrowIfNull( preview );
        if ( !ReferenceEquals( preview.Owner, this ) )
        {
            throw new BookOperationRefusedException( ErrorText.SourceTransformationChanged );
        }
        if ( !preview.CanApply )
        {
            throw new BookOperationRefusedException( ErrorText.HtmlMoveRefused );
        }
        return ApplySourceTransformationsAsync( preview.Changes, ct );
    }
}
