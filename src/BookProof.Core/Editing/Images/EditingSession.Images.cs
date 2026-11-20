namespace BookProof.Core;

public sealed partial class EditingSession
{
    /// <summary>Imports/registers the asset and edits its XHTML reference in one undoable private-book transaction.</summary>
    public async Task<SourceStructureResult> ImportImageAsync( SourceBuffer buffer, int anchor, int active, ImageEdit edit, ImageAsset? asset, CancellationToken ct = default )
    {
        if ( !Buffers.Contains( buffer ) || buffer.Side != BookSide.Revision || buffer.ReadOnly || Project.After?.FindDocument( buffer.Path ) is null )
        {
            throw new InvalidOperationException( ErrorText.TheOriginalIsReadOnly );
        }
        if ( buffer.Error is not null )
        {
            throw new InvalidDataException( ErrorText.ImageRequiresValidDrafts );
        }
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
