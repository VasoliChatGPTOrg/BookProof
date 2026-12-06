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
            } ).ConfigureAwait(false);
            using var file = files is [ var chosen, .. ] ? chosen : null;
            if ( file is null || !request.IsCurrent )
                return;
            await OpenBookAsync( side, async token =>
            {
                var stream = await file.OpenReadAsync().ConfigureAwait(false);
                await using var stream1 = stream.ConfigureAwait(false);
                return await Book.LoadStreamAsync( file.Name, stream, token ).ConfigureAwait(false);
            }, null, request ).ConfigureAwait(false);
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
        } ).ConfigureAwait(false);
        if ( file is null || !ReplacementSessionCurrent( session ) || session.ChangeVersion != version )
            return;

        await ExportRevisionAsync( ( book, _ ) => EpubExport.ValidateDestination( book, file.Name, [] ),
            async ( book, _ ) =>
            {
                var bytes = await book.ExportBytesAsync().ConfigureAwait(false);
                var stream = await file.OpenWriteAsync().ConfigureAwait(false);
                await using var stream1 = stream.ConfigureAwait(false);
                await stream.WriteAsync( bytes ).ConfigureAwait(false);
            } ).ConfigureAwait(false);
    }
}
