namespace Vipl.BookProof.Core;

public sealed partial class EditingSession
{
    private readonly Guid _styleOptimizationSession = Guid.NewGuid();

    public async Task<StyleOptimizationPreview> PreviewStyleOptimizationAsync( StyleOptimizationRequest request, CancellationToken ct = default )
    {
        var book = Project.After ?? throw new BookOperationRefusedException( ErrorText.OpenARevisionEPUBFirst );
        var drafts = CaptureRevisionDrafts( book );
        var stamp = new StyleOptimizationStamp( _styleOptimizationSession, ChangeVersion, BookRevision.Capture( book ),
            [ .. Buffers.Select( buffer => ( buffer, buffer.Revision ) ) ] );
        var snapshot = BookSnapshot.Capture( book, ct );
        var profile = Project.Profile;
        var plan = await Task.Run( async () =>
            {
                var staged = await StageRevisionDraftsAsync( snapshot, drafts, profile, ct ).ConfigureAwait( false );
                return await StyleOptimizer.PreviewAsync( staged, request, profile, ct ).ConfigureAwait( false );
            },
            ct ).ConfigureAwait( false );
        ct.ThrowIfCancellationRequested();
        RequireOptimizationStamp( stamp );
        return new( request, plan.Files, plan.Suggestions, plan.Notices, plan.Summary, stamp, plan.Prepared );
    }

    public async Task<ImmutableArray<SourceFileTransformation>> ApplyStyleOptimizationAsync( StyleOptimizationPreview preview, string? suggestionId = null, string? approvedName = null, CancellationToken ct = default )
    {
        RequireOptimizationStamp( preview.Stamp );
        if ( preview.Request.Mode != StyleOptimizationMode.RefactorSuggestions )
        {
            if ( preview.Files.IsEmpty )
                return [];
            await RevisionTransactionAsync( async ( _, token ) => new RevisionEdit( await preview.Prepared.RestoreAsync( token ).ConfigureAwait( false ), preview.Files ),
                ErrorText.OptimizationTargetChanged, ct ).ConfigureAwait( false );
            return preview.Files;
        }
        var suggestion = preview.Suggestions.FirstOrDefault( candidate => candidate.Style.Id == suggestionId );
        if ( suggestion is null || string.IsNullOrWhiteSpace( approvedName ) )
        {
            throw new BookOperationRefusedException( ErrorText.OptimizationApproveName );
        }
        var profile = Project.Profile;
        var files = suggestion.Files;
        await RevisionTransactionAsync( async ( book, token ) =>
            {
                var before = book.CaptureSourceResources( token );
                var existing = EditConformance.Findings( book, profile, token );
                await StyleRefactoring.ApplyAsync( book, suggestion, approvedName, token ).ConfigureAwait( false );
                EditConformance.ThrowIfIntroduced( existing, book, profile, token );
                files = files.AddRange( SourceOffsetMapping.MetadataChanges( before, book, token ) );
                return new RevisionEdit( book, files );
            },
            ErrorText.OptimizationTargetChanged,
            ct ).ConfigureAwait( false );
        return files;
    }

    private void RequireOptimizationStamp( StyleOptimizationStamp stamp )
    {
        if ( !OptimizationStampIsCurrent( stamp ) )
        {
            throw new BookOperationRefusedException( ErrorText.OptimizationTargetChanged );
        }
    }

    private bool OptimizationStampIsCurrent( StyleOptimizationStamp stamp )
        => stamp.Session == _styleOptimizationSession && stamp.Version == ChangeVersion && stamp.Revision.MatchesCurrent( Project.After )
            && Buffers.Count == stamp.Buffers.Length && stamp.Buffers.All( entry => entry.Buffer.Revision == entry.Revision && Buffers.Contains( entry.Buffer ) );
}
