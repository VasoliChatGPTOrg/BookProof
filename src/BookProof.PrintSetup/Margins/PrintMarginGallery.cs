using Avalonia.Controls.Primitives;

namespace Vipl.BookProof.PrintSetup;

/// <summary>
/// The presets behind the ribbon's Margins button (#416: "compact Margins dropdown with common named presets, visual
/// diagrams, exact values, current selection and More/Custom"; the V17 margin menu): each preset is one click, the current
/// one is marked, and Custom margins runs the command itself, which reveals the editable edges in the inspector.
/// </summary>
internal sealed class PrintMarginGallery
{
    private const int MostColumns = 3;

    private readonly Func<PrintProfileEditor> _editor;
    private readonly PrintGallery _gallery;
    private readonly UniformGrid _presets = new()
    {
        Name = "PrintMarginPresets",
        Classes = { StudioClasses.GalleryGrid }
    };

    /// <param name="editor">The editor of the open project's profile.</param>
    /// <param name="custom">The host's button for the command that reveals the edges in the inspector.</param>
    public PrintMarginGallery( Func<PrintProfileEditor> editor, Button custom )
    {
        _editor = editor;
        _gallery = new( PrintSetupText.PrintCommandMargins, _presets, Show );
        _gallery.Explain( PrintSetupText.PrintMarginNote );
        _gallery.End( custom );
    }

    public Flyout Flyout => _gallery.Flyout;

    /// <summary>Lists the presets for the profile as it stands: its unit, its page and the margins it resolves to, in as many columns as there is room for.</summary>
    private string Show()
    {
        var width = StudioLayout.Number( "PrintMargins.PresetWidth" );
        _presets.Columns = Math.Clamp( ( int ) ( _gallery.Fit( MostColumns * width ) / width ), 1, MostColumns );
        var editor = _editor();
        var unit = PrintSettingsPanel.UnitOf( editor.Profile );
        var stated = editor.StatusOf( PrintMargins.SettingKey ).Effective.Value.Text;
        _presets.Children.Clear();
        _presets.Children.AddRange( PrintMargins.All.Select( preset => _gallery.Choice( preset.Id,
            MarginPicker.MarginRow( preset, unit, () => PrintPageSizes.Trim( _editor().Profile ) ),
            PrintSettingText.Margins( preset, unit ),
            preset.Id == stated,
            () => _editor().Edit( PrintMargins.SettingKey, PrintSettingValue.Of( preset.Id ) ) ) ) );
        return PrintMargins.Find( stated ) is { } margins ? PrintSettingText.Margins( margins, unit ) : stated;
    }
}
