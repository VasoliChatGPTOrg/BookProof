namespace Vipl.BookProof.Preparation;

/// <summary>Ordered text transform rules over the Revision: a dry run that changes nothing, then an explicit apply of chosen changes.</summary>
public static class TextTransformSessionEdits
{
    extension( EditingSession session )
    {
        /// <summary>
        /// Runs the enabled rules over copies of every content document of the Revision as it stands with its valid drafts;
        /// the Revision, its drafts and the history are left as they were.
        /// </summary>
        /// <exception cref="BookOperationRefusedException">No Revision is open, a draft is invalid or conflicts, or a rule cannot run.</exception>
        public async Task<TextTransformPreview> PreviewTextTransformsAsync( TransformRuleSet rules, CancellationToken ct = default )
        {
            ArgumentNullException.ThrowIfNull( rules );
            return await session.PreviewRevisionAsync( staged => TransformPipeline.Run( rules, RevisionTransforms.ContentSources( staged ), session, ct ), ct );
        }

        /// <summary>
        /// Writes the accepted changes of a preview, or all of them, as one undoable step. The preview must come from this
        /// session, and every document it changes must still read as it did, or nothing is written.
        /// </summary>
        /// <returns>The documents written, with their source before and after.</returns>
        /// <exception cref="BookOperationRefusedException">The preview is out of date or from another session, or an accepted change needs one left out.</exception>
        public async Task<ImmutableArray<SourceFileTransformation>> ApplyTextTransformsAsync( TextTransformPreview preview, IEnumerable<int>? accepted = null,
            CancellationToken ct = default )
        {
            return await RevisionTransforms.ApplyAcceptedAsync( session, preview, accepted, ct );
        }
    }
}
