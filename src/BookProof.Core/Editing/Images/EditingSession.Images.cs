namespace BookProof.Core;

public sealed partial class EditingSession
{
    public async Task<SourceStructureResult> RemoveImageAsync( SourceBuffer buffer, int anchor, int active, CancellationToken ct = default )
    {
        RequireRevisionContent( buffer );
        var profile = Project.Profile;
        SourceStructureResult? result = null;
        await RevisionTransactionAsync( async ( book, token ) =>
        {
            var path = buffer.Path;
            result = SourceImages.Remove( book, path, anchor, active, token );
            var existing = EditConformance.Findings( book, profile, token );
            var edited = await book.ApplyTextSourcesAsync( [ new TextResourceEdit( path, result.Text ) ], token ).ConfigureAwait( false );
            EditConformance.ThrowIfIntroduced( existing, edited, profile, token );
            return edited;
        },
            ErrorText.ImageContextChanged,
            ct );
        return result ?? throw new InvalidOperationException( ErrorText.ImageContextChanged );
    }

    /// <summary>Imports/registers the asset and edits its XHTML reference in one undoable private-book transaction.</summary>
    public async Task<SourceStructureResult> ImportImageAsync( SourceBuffer buffer, int anchor, int active, ImageEdit edit, ImageAsset? asset, CancellationToken ct = default )
    {
        RequireRevisionContent( buffer );
        var profile = Project.Profile;
        var sourcePath = buffer.Path;
        SourceStructureResult? result = null;
        await RevisionTransactionAsync( async ( book, token ) =>
        {
            var path = asset is null ? edit.Path : BookImages.Import( book, asset );
            var resource = BookImages.Register( book, path );
            result = SourceImages.Apply( book.GetDocumentSource( sourcePath ), anchor, active, edit with
            {
                Path = path
            }, resource, sourcePath, profile, token );
            await book.ReplaceDocumentSourceAsync( sourcePath, result.Text, token ).ConfigureAwait( false );
        },
            ErrorText.ImageContextChanged,
            ct );
        return result ?? throw new InvalidOperationException( ErrorText.ImageContextChanged );
    }
}
