using Avalonia.Platform.Storage;
using Vipl.BookProof.PrintModel.Localization;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private BrowserPrintFile? _browserPrintFile;

    /// <summary>
    /// Issue #567: a browser save picker gives a file without a local path, so the print output the browser head writes goes to the
    /// file the picker chose. The print workspace carries it as a path made of a unique folder and the file's name, which its
    /// status messages show; the path names nothing on disk and is good for one write.
    /// </summary>
    private async Task<string?> ChooseBrowserPrintFileAsync( string name, string pattern, string title )
    {
        _browserPrintFile?.Dispose();
        _browserPrintFile = null;
        var file = await StorageProvider.SaveFilePickerAsync( new FilePickerSaveOptions
        {
            SuggestedFileName = name,
            DefaultExtension = Path.GetExtension( name ).TrimStart( '.' ),
            ShowOverwritePrompt = true,
            FileTypeChoices = [ new( title )
            {
                Patterns = [ pattern ]
            } ]
        } );
        if ( file is null )
            return null;

        _browserPrintFile = new( $"{BrowserPrintFile.Root}{Guid.NewGuid():N}/{file.Name}", file );
        return _browserPrintFile.Path;
    }

    /// <summary>Writes print output to the browser file chosen for that path; a path that names no chosen file is refused.</summary>
    private async Task WriteBrowserPrintFileAsync( string path, ReadOnlyMemory<byte> content )
    {
        if ( content.IsEmpty )
        {
            throw new BookOperationRefusedException( PrintModelText.ThePrintHasNothingToWrite );
        }

        if ( _browserPrintFile is not { } chosen || chosen.Path != path )
        {
            throw new BookOperationRefusedException( PrintModelText.ChoosePrintPdfDestination );
        }

        _browserPrintFile = null;
        using ( chosen )
        {
            await using var stream = await chosen.File.OpenWriteAsync();
            await stream.WriteAsync( content );
        }
    }

    /// <summary>The file a browser save picker chose for print output, with the path the print workspace knows it by.</summary>
    private sealed record BrowserPrintFile( string Path, IStorageFile File ) : IDisposable
    {
        /// <summary>The first segment of every browser print path, which no real file path in the browser has.</summary>
        internal const string Root = "browser-print/";

        public void Dispose() => File.Dispose();
    }
}
