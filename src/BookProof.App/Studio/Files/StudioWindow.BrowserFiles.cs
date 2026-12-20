using Avalonia.Platform.Storage;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    /// <summary>The media type a browser file input accepts for a scan.</summary>
    private const string PdfMimeType = "application/pdf";

    private Task OpenBrowserBookAsync( BookSide side, string title, string[] patterns )
        => ReplaceInputAsync( async request =>
        {
            string[] mimeTypes = side == BookSide.Original ? [ EpubFormat.MimeType, EpubFormat.Html, EpubFormat.Xhtml ] : [ EpubFormat.MimeType ];
            using var file = await PickBrowserFileAsync( title, patterns, mimeTypes );
            if ( file is null || !request.IsCurrent )
                return;
            await ProjectReader.OpenBookAsync( side, async token =>
            {
                await using var stream = await file.OpenReadAsync();
                return await Book.LoadStreamAsync( file.Name, stream, token );
            }, null, request );
        } );

    /// <summary>Opens a scan the browser's file input chose; its bytes are read and rendered inside the tab (#572).</summary>
    private Task OpenBrowserPdfAsync()
        => ReplaceInputAsync( async request =>
        {
            using var file = await PickBrowserFileAsync( UiText.OriginalPDF, [ FilePatterns.Pdf ], [ PdfMimeType ] );
            if ( file is null || !request.IsCurrent )
                return;
            await ProjectReader.OpenPdfAsync( async token =>
            {
                await using var stream = await file.OpenReadAsync();
                return await _files.Scans.ReadAsync( stream, token );
            }, file.Name, null, request );
        } );

    private async Task<IStorageFile?> PickBrowserFileAsync( string title, string[] patterns, string[] mimeTypes )
    {
        var files = await StorageProvider.OpenFilePickerAsync( new FilePickerOpenOptions
        {
            Title = title,
            AllowMultiple = false,
            FileTypeFilter = [ new( title )
            {
                Patterns = patterns, MimeTypes = mimeTypes
            } ]
        } );
        return files is [ var chosen, .. ] ? chosen : null;
    }

    private async Task ExportBrowserBookAsync( string name )
    {
        var session = Session;
        var version = session.ChangeVersion;
        using var file = await Storage.SaveEpubFileAsync( StorageProvider, name );
        if ( file is null || !ProjectReader.ReplacementSessionCurrent( session ) || session.ChangeVersion != version )
            return;

        await ExportToBrowserFileAsync( file, book => book.ExportBytesAsync() );
    }

    /// <summary>
    /// Writes an EPUB copy into the file a save picker gave, through the same checks as Export EPUB (drafts applied, validation). The
    /// copy is the revision itself or bytes made from it, such as a reference export (#686); the completion text reports the latter.
    /// </summary>
    private Task ExportToBrowserFileAsync( IPickedFile file, Func<Book, Task<byte[]>> export, Func<string?>? completion = null ) =>
        Writes.ExportRevisionAsync( ( book, _ ) => EpubExport.ValidateDestination( book, file.Name, [] ),
            async ( book, _ ) =>
            {
                var bytes = await export( book );
                await using var stream = await file.OpenWriteAsync();
                await stream.WriteAsync( bytes );
            },
            completion );
}
