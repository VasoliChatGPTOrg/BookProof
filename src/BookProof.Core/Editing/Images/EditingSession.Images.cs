namespace BookProof.Core;

public sealed partial class EditingSession
{
    public Task<SourceStructureResult> RemoveImageAsync( SourceBuffer buffer, int anchor, int active, CancellationToken ct = default )
        => RemoveElementAsync( buffer, anchor, active, HtmlTags.Image, ErrorText.PlaceImageCaretOrSelectImage, ErrorText.ImageContextChanged, ct );

    public async Task<SourceStructureResult> AlignImageAsync( SourceBuffer buffer, int anchor, int active, string alignment, CancellationToken ct = default )
    {
        RequireRevisionContent( buffer );
        var profile = Project.Profile;
        var source = buffer.Draft;
        SourceStructureResult? result = null;
        await RevisionTransactionAsync( async ( book, token ) =>
        {
            result = await DirectFormatting.ImageAsync( book, buffer.Path, source, anchor, active, alignment, profile, token ).ConfigureAwait( false );
        },
            ErrorText.ImageContextChanged,
            ct ).ConfigureAwait( false );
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

    /// <summary>Makes an existing image, or an imported copy of <paramref name="asset"/>, the EPUB cover in one undoable transaction.</summary>
    public Task SetCoverAsync( string? path, ImageAsset? asset, CancellationToken ct = default ) => RevisionTransactionAsync( ( book, _ ) =>
    {
        BookCover.Apply( book, asset is null ? path ?? throw new InvalidDataException( ErrorText.ChooseAnImageInThisBook ) : BookImages.Import( book, asset ) );
        return Task.CompletedTask;
    },
        ErrorText.ImageContextChanged,
        ct );
}
