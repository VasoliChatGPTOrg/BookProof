namespace Vipl.BookProof.Preparation;

/// <summary>Ordered HTML transform rules over the Revision: a dry run that changes nothing, then an explicit apply of chosen changes.</summary>
public static class HtmlTransformSessionEdits
{
    extension( EditingSession session )
    {
        /// <summary>
        /// Runs the enabled rules over copies of the Revision's content as it stands with its valid drafts, protecting navigation;
        /// the Revision, its drafts and the history are left as they were.
        /// </summary>
        /// <exception cref="BookOperationRefusedException">No Revision is open, a draft is invalid or conflicts, or a rule cannot run.</exception>
        public async Task<HtmlTransformPreview> PreviewHtmlTransformsAsync( HtmlTransformRuleSet rules, CancellationToken ct = default )
        {
            ArgumentNullException.ThrowIfNull( rules );
            return await session.PreviewRevisionAsync( staged =>
            {
                var sources = RevisionTransforms.ContentSources( staged, EpubNavigationFiles.NavigationPath( staged ) );
                var ncx = HtmlTransformPipeline.NavigationSources( staged.Resources, EpubNavigationFiles.NcxPath( staged ) );
                return HtmlTransformPipeline.Run( rules, sources, ncx, session, ct );
            },
                ct );
        }

        /// <summary>
        /// Writes the accepted changes of a preview, or every change that can be accepted, as one undoable step. The preview
        /// must come from this session, and every document it changes must still read as it did, or nothing is written.
        /// </summary>
        /// <returns>The documents written, with their source before and after.</returns>
        /// <exception cref="BookOperationRefusedException">The preview is out of date or from another session, or an accepted change cannot be written.</exception>
        public Task<ImmutableArray<SourceFileTransformation>> ApplyHtmlTransformsAsync( HtmlTransformPreview preview, IEnumerable<int>? accepted = null, CancellationToken ct = default ) =>
            RevisionTransforms.ApplyAcceptedAsync( session, preview, accepted, ct );
    }
}
