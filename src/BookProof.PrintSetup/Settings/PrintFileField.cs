using Avalonia.Media.Imaging;

namespace Vipl.BookProof.PrintSetup;

/// <summary>
/// The editor of a file setting, the replacement cover image (#593): the path as the profile writes it across the field, a Browse
/// button below it that asks for an image file, and a preview of the image the print will use with its size and type. The preview shows
/// only an image the print can read, so a missing or refused file shows none and the field's problems line says why.
/// A picker that is cancelled states nothing.
/// </summary>
public sealed class PrintFileField
{
    private readonly Func<Task<string?>>? _pick;
    private Bitmap? _shown;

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
        var trimmed = path.Trim();
        var cover = embedded is not null ? new PrintReplacementCover( embedded.Name, embedded.MediaType, embedded.Bytes )
            : trimmed.Length == 0 ? null : PrintReplacementCover.Load( trimmed, out _ );
        var image = cover is null ? null : DisplayImage.Decode( cover.Bytes );
        Preview.Source = image;
        _shown?.Dispose();
        _shown = image;
        Preview.IsVisible = image is not null;
        Details.IsVisible = image is not null;
        Details.Text = image is null || cover is null ? "" : ControlsText.Format( PrintSetupText.PrintCoverPreviewDetails, image.PixelSize.Width, image.PixelSize.Height, cover.MediaType );
    }
}
