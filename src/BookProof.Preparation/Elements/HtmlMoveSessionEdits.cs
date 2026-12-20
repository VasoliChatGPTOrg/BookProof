using Vipl.BookProof.Projects.Localization;

namespace Vipl.BookProof.Preparation;

/// <summary>Moves of elements within documents of the Revision (#601): a dry run that changes nothing, then an explicit apply.</summary>
public static class HtmlMoveSessionEdits
{
    extension( EditingSession session )
    {
        /// <summary>Plans the move over copies of every content document of the Revision as it stands with its valid drafts.</summary>
        /// <exception cref="BookOperationRefusedException">No Revision is open, a draft is invalid or conflicts, or a selector cannot be read.</exception>
        public async Task<HtmlMovePreview> PreviewHtmlMoveAsync( HtmlMoveRule rule, CancellationToken ct = default )
        {
            ArgumentNullException.ThrowIfNull( rule );
            return await session.PreviewRevisionAsync( staged => HtmlMovePipeline.Run( rule, RevisionTransforms.ContentSources( staged ), session, ct ), ct );
        }

        /// <summary>
        /// Writes a planned move as one undoable step. The plan must come from this session, no document may refuse it, and every
        /// document it changes must still read as it did, or nothing is written.
        /// </summary>
        /// <exception cref="BookOperationRefusedException">The plan is refused, out of date or from another session.</exception>
        public Task ApplyHtmlMoveAsync( HtmlMovePreview preview, CancellationToken ct = default )
        {
            ArgumentNullException.ThrowIfNull( preview );
            if ( !ReferenceEquals( preview.Owner, session ) )
            {
                throw new BookOperationRefusedException( ProjectsErrors.SourceTransformationChanged );
            }
            return preview.CanApply
                ? session.ApplySourceTransformationsAsync( preview.Changes, ct )
                : throw new BookOperationRefusedException( PreparationText.HtmlMoveRefused );
        }
    }
}
