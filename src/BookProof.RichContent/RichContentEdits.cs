using Vipl.BookProof.StyleEngine.Localization;
using Vipl.BookProof.EpubNavigation;

namespace Vipl.BookProof.RichContent;

/// <summary>Applies image, caption, figure list and table changes through the shared editing transactions.</summary>
public static class RichContentEdits
{
    extension( EditingSession session )
    {
        public Task<SourceStructureResult> DeleteTableAsync( SourceBuffer buffer, int anchor, int active, CancellationToken ct = default )
            => session.RemoveElementAsync( buffer, anchor, active, HtmlTags.Table, RichContentText.SelectTableCellFirst, RichContentText.SelectTableCellFirst, ct );

        public Task<SourceStructureResult> ApplyCaptionAsync( SourceBuffer buffer, int anchor, int active, string caption, CancellationToken ct = default )
            => session.EditSelectedXhtmlAsync( buffer, ( source, profile, token ) => SourceCaptions.Apply( source, anchor, active, caption, profile, token ), ct );

        /// <summary>Inserts or regenerates the list of figures in one document as one undoable transaction.</summary>
        public Task<SourceStructureResult> ApplyFigureListAsync( SourceBuffer buffer, int anchor, int active, string heading, IReadOnlyList<FigureEntry> figures, CancellationToken ct = default )
            => session.EditSelectedXhtmlAsync( buffer, ( source, _, token ) => FigureList.Apply( source, buffer.Path, anchor, active, heading, figures, token ), ct );

        public Task<SourceStructureResult> RemoveImageAsync( SourceBuffer buffer, int anchor, int active, CancellationToken ct = default )
            => session.RemoveElementAsync( buffer, anchor, active, HtmlTags.Image, StyleEngineErrors.PlaceImageCaretOrSelectImage, StyleEngineErrors.ImageContextChanged, ct );

        public Task<SourceStructureResult> AlignImageAsync( SourceBuffer buffer, int anchor, int active, string alignment, CancellationToken ct = default )
            => session.EditSelectedStructureAsync( buffer,
                ( book, source, profile, token ) => DirectFormatting.ImageAsync( book, buffer.Path, source, anchor, active, alignment, profile, token ),
                StyleEngineErrors.ImageContextChanged,
                ct );

        /// <summary>Imports/registers the asset and edits its XHTML reference in one undoable private-book transaction.</summary>
        public async Task<SourceStructureResult> ImportImageAsync( SourceBuffer buffer, int anchor, int active, ImageEdit edit, ImageAsset? asset, CancellationToken ct = default )
        {
            session.RequireRevisionContent( buffer );
            var profile = session.Project.Profile;
            var sourcePath = buffer.Path;
            SourceStructureResult? result = null;
            await session.EditRevisionAsync( async ( book, token ) =>
                {
                    var path = asset is null ? edit.Path : BookImages.Import( book, asset );
                    var resource = BookImages.Register( book, path );
                    result = SourceImages.Apply( book.GetDocumentSource( sourcePath ), anchor, active, edit with
                    {
                        Path = path
                    }, resource, sourcePath, profile, token );
                    await book.ReplaceDocumentSourceAsync( sourcePath, result.Text, token ).ConfigureAwait( false );
                },
                StyleEngineErrors.ImageContextChanged,
                ct );
            return result ?? throw new InvalidOperationException( StyleEngineErrors.ImageContextChanged );
        }

        /// <summary>Makes an existing image, or an imported copy of <paramref name="asset"/>, the EPUB cover in one undoable transaction.</summary>
        public Task SetCoverAsync( string? path, ImageAsset? asset, CancellationToken ct = default )
            => session.EditRevisionAsync( book => BookCover.Apply( book,
                asset is null ? path ?? throw new InvalidDataException( RichContentText.ChooseAnImageInThisBook ) : BookImages.Import( book, asset ) ),
                StyleEngineErrors.ImageContextChanged,
                ct );
    }
}
