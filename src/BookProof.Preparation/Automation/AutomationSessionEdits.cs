namespace Vipl.BookProof.Preparation;

/// <summary>Automation plans over the Revision (#469): a dry run that changes nothing, then an explicit apply as one undoable step.</summary>
public static class AutomationSessionEdits
{
    extension( EditingSession session )
    {
        /// <summary>
        /// Runs the enabled stages of a plan in order over copies of every content document of the Revision as it stands with
        /// its valid drafts; the Revision, its drafts and the history are left as they were, also when the run is canceled.
        /// </summary>
        /// <exception cref="BookOperationRefusedException">No Revision is open, or a draft is invalid or conflicts.</exception>
        public async Task<AutomationPreview> PreviewAutomationAsync( AutomationPlan plan, IProgress<AutomationProgress>? progress = null, CancellationToken ct = default )
        {
            ArgumentNullException.ThrowIfNull( plan );
            return await session.PreviewRevisionAsync( staged => AutomationPipeline.Run( plan, RevisionTransforms.ContentSources( staged, EpubNavigationFiles.NavigationPath( staged ) ),
                staged.Resources.Snapshot(), session, progress, ct, EpubNavigationFiles.NcxPath( staged ) ),
                ct );
        }

        /// <summary>
        /// Writes what a preview's plan changes, or what its chosen stages change, as one undoable step. The preview must come
        /// from this session, and every document it changes must still read as it did, or nothing is written.
        /// </summary>
        /// <param name="preview">A preview of this session.</param>
        /// <param name="acceptedStages">The one-based numbers of the stages to apply, or null for every enabled stage.</param>
        /// <param name="ct">Cancels before anything is written.</param>
        /// <returns>The documents written, with their source before and after.</returns>
        /// <exception cref="BookOperationRefusedException">The preview is out of date or from another session, or a stage is refused.</exception>
        public Task<ImmutableArray<SourceFileTransformation>> ApplyAutomationAsync( AutomationPreview preview, IEnumerable<int>? acceptedStages = null, CancellationToken ct = default ) =>
            RevisionTransforms.ApplyAcceptedAsync( session, preview, acceptedStages, ct );
    }
}
