using Avalonia.Platform.Storage;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private Task OpenBrowserBookAsync( BookSide side, string title, string[] patterns )
        => ReplaceInputAsync( async request =>
        {
            var mimeTypes = side == BookSide.Original
                ? new[] { EpubFormat.MimeType, EpubFormat.Html, EpubFormat.Xhtml }
                : [ EpubFormat.MimeType ];
            var files = await StorageProvider.OpenFilePickerAsync( new FilePickerOpenOptions
            {
                Title = title,
                AllowMultiple = false,
                FileTypeFilter = [ new( title )
                {
                    Patterns = patterns, MimeTypes = mimeTypes
                } ]
            } );
            using var file = files is [ var chosen, .. ] ? chosen : null;
            if ( file is null || !request.IsCurrent )
                return;
            await OpenBookAsync( side, async token =>
            {
                await using var stream = await file.OpenReadAsync();
                return await Book.LoadStreamAsync( file.Name, stream, token );
            }, null, request );
        } );

    private async Task ExportBrowserBookAsync( string name )
    {
        var session = Session;
        var version = session.ChangeVersion;
        using var file = await StorageProvider.SaveFilePickerAsync( new FilePickerSaveOptions
        {
            SuggestedFileName = name,
            DefaultExtension = EpubFormat.Extension.TrimStart( '.' ),
            ShowOverwritePrompt = true,
            FileTypeChoices = [ new( UiText.ExportEPUB )
            {
                Patterns = [ FilePatterns.Epub ], MimeTypes = [ EpubFormat.MimeType ]
            } ]
        } );
        if ( file is null || !ReplacementSessionCurrent( session ) || session.ChangeVersion != version )
            return;

        await ExportRevisionAsync( ( book, _ ) => EpubExport.ValidateDestination( book, file.Name, [] ),
            async ( book, _ ) =>
            {
                var bytes = await book.ExportBytesAsync();
                await using var stream = await file.OpenWriteAsync();
                await stream.WriteAsync( bytes );
            } );
    }
}
