using Vipl.BookProof.Projects.Localization;

namespace Vipl.BookProof.Formatting;

/// <summary>Explicit style optimization is applied only to the revision that produced the preview.</summary>
public static partial class StyleOptimization
{
    extension( EditingSession session )
    {
        public async Task<StyleOptimizationPreview> PreviewStyleOptimizationAsync( StyleOptimizationRequest request, CancellationToken ct = default )
        {
            var stamp = new RevisionDraftStamp( session );
            var profile = session.Project.Profile;
            var plan = await session.PreviewRevisionAsync( ( staged, token ) => StyleOptimizationPlan.PreviewAsync( staged, request, profile, token ), ct );
            RequireCurrent( session, stamp );
            return new( request, plan.Files, plan.Suggestions, plan.Notices, plan.Summary, stamp, plan.Prepared );
        }

        public async Task<ImmutableArray<SourceFileTransformation>> ApplyStyleOptimizationAsync( StyleOptimizationPreview preview,
            string? suggestionId = null, string? approvedName = null, CancellationToken ct = default )
        {
            RequireCurrent( session, preview.Stamp );
            if ( preview.Request.Mode != StyleOptimizationMode.RefactorSuggestions )
            {
                if ( preview.Files.IsEmpty )
                    return [];
                return await session.TransformRevisionAsync( async ( _, token ) => ( await preview.Prepared.RestoreAsync( token ).ConfigureAwait( false ), preview.Files ),
                    ProjectsErrors.OptimizationTargetChanged, ct );
            }
            var suggestion = preview.Suggestions.FirstOrDefault( candidate => candidate.Style.Id == suggestionId );
            if ( suggestion is null || string.IsNullOrWhiteSpace( approvedName ) )
            {
                throw new BookOperationRefusedException( FormattingText.OptimizationApproveName );
            }
            var profile = session.Project.Profile;
            return await session.TransformRevisionAsync( async ( book, token ) =>
                {
                    var before = book.CaptureSourceResources( token );
                    var existing = EditConformance.Findings( book, profile, token );
                    await StyleRefactoring.ApplyAsync( book, suggestion, approvedName, token ).ConfigureAwait( false );
                    EditConformance.ThrowIfIntroduced( existing, book, profile, token );
                    var files = suggestion.Files.AddRange( SourceOffsetMapping.MetadataChanges( before, book, token ) );
                    return ( book, files );
                },
                ProjectsErrors.OptimizationTargetChanged,
                ct );
        }
    }

    private static void RequireCurrent( EditingSession session, RevisionDraftStamp stamp )
    {
        if ( !stamp.IsCurrent( session ) )
        {
            throw new BookOperationRefusedException( ProjectsErrors.OptimizationTargetChanged );
        }
    }
}
