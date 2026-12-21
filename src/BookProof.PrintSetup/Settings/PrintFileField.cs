using Avalonia.Media.Imaging;

namespace Vipl.BookProof.PrintSetup;

/// <summary>
/// The editor of a file setting, the replacement cover image (#593): the path as the profile writes it across the field, a Browse
/// button below it that asks for an image file, and a preview of the image the print will use with its size and type. The preview shows
/// only an image the print can read, so a missing or refused file shows none and the field's problems line says why.
/// A picker that is cancelled states nothing. A file is read and decoded off the UI thread (#689, transferred from #593), and a newer
/// path supersedes a read still running; an embedded cover is already in memory and is shown at once.
/// </summary>
public sealed class PrintFileField
{
    private readonly Func<Task<string?>>? _pick;
    private Bitmap? _shown;
    private CancellationTokenSource? _reading;

    internal PrintFileField( PrintSettingDefinition definition, string value, Func<Task<string?>>? pick, Action<PrintSettingValue> state, PrintProfileCoverAsset? embedded )
    {
        _pick = pick;
        Path = new()
        {
            Text = value,
            MaxLength = PrintSettingDefinition.MaximumTextLength
        };
        Browse = new()
        {
            Content = PrintSetupText.PrintSettingBrowseFile,
            Classes = { StudioClasses.CommandSurface, StudioClasses.Command },
            IsEnabled = pick is not null
        };
        Describe( Browse, ControlsText.Format( PrintSetupText.PrintSettingBrowseFileNamed, PrintSettingText.Label( definition ) ) );
        Preview = new()
        {
            Name = "PrintSettingPreview_" + definition.Key,
            Classes = { StudioClasses.PrintCoverPreview }
        };
        Describe( Preview, PrintSetupText.PrintCoverPreview );
        Details = Text( "", StudioClasses.Muted );
        Root = new()
        {
            Classes = { StudioClasses.PrintSetting },
            Children = { Path, Browse, Preview, Details }
        };
        ShowPreview( value, embedded );
        // Listen after initialization so a queued TextChanged for the starting path cannot clear the embedded preview.
        Path.WhenTextChanges( () =>
        {
            ShowPreview( Path.Text ?? "" );
            state( PrintSettingValue.Of( Path.Text ?? "" ) );
        } );
        Browse.Click += async ( _, _ ) => await BrowseAsync();
    }

    public StackPanel Root { get; }
    public TextBox Path { get; }
    public Button Browse { get; }
    public Image Preview { get; }
    public TextBlock Details { get; }

    /// <summary>Completes when the preview shows the image at the newest path, or none where the print could not read it.</summary>
    public Task PreviewLoaded { get; private set; } = Task.CompletedTask;

    /// <summary>Asks for an image file and states its path; a cancelled picker leaves the field and the profile as they were.</summary>
    private async Task BrowseAsync()
    {
        if ( _pick is null || await _pick() is not { } picked )
            return;
        Path.Text = picked;
    }

    /// <summary>Shows the image at the path as the print would read it, or nothing where the print could not.</summary>
    private void ShowPreview( string path, PrintProfileCoverAsset? embedded = null )
    {
        _reading?.Cancel();
        _reading?.Dispose();
        _reading = null;
        var trimmed = path.Trim();
        if ( embedded is not null )
        {
            Show( Decode( new( embedded.Name, embedded.MediaType, embedded.Bytes ) ) );
            PreviewLoaded = Task.CompletedTask;
            return;
        }

        // The image of the previous path no longer describes the field while the new one is read.
        Show( null );
        if ( trimmed.Length == 0 )
        {
            PreviewLoaded = Task.CompletedTask;
            return;
        }

        var reading = new CancellationTokenSource();
        _reading = reading;
        PreviewLoaded = ReadPreviewAsync( trimmed, reading.Token );
    }

    /// <summary>Reads and decodes the file on the thread pool, then shows it unless a newer path superseded it.</summary>
    private async Task ReadPreviewAsync( string path, CancellationToken superseded )
    {
        DecodedCover? read;
        try
        {
            read = await Task.Run( () => PrintReplacementCover.Load( path, out _ ) is { } cover ? Decode( cover ) : null, superseded );
        }
        catch ( OperationCanceledException ) when ( superseded.IsCancellationRequested )
        {
            return;
        }

        if ( superseded.IsCancellationRequested )
        {
            read?.Image.Dispose();
            return;
        }

        Show( read );
    }

    private void Show( DecodedCover? decoded )
    {
        Preview.Source = decoded?.Image;
        _shown?.Dispose();
        _shown = decoded?.Image;
        Preview.IsVisible = decoded is not null;
        Details.IsVisible = decoded is not null;
        Details.Text = decoded is null ? "" : ControlsText.Format( PrintSetupText.PrintCoverPreviewDetails, decoded.Image.PixelSize.Width, decoded.Image.PixelSize.Height, decoded.MediaType );
    }

    private static DecodedCover? Decode( PrintReplacementCover cover ) => DisplayImage.Decode( cover.Bytes ) is { } image ? new( image, cover.MediaType ) : null;

    /// <summary>A decoded preview image and the media type the print reads it as.</summary>
    private sealed record DecodedCover( Bitmap Image, string MediaType );
}
