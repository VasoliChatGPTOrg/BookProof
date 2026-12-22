using Avalonia.Controls.Primitives;

namespace Vipl.BookProof.PrintSetup;

/// <summary>
/// The presets behind the ribbon's Margins button (#416: "compact Margins dropdown with common named presets, visual
/// diagrams, exact values, current selection and More/Custom"; the V17 margin menu): each preset is one click, the current
/// one is marked, and Custom margins runs the command itself, which reveals the editable edges in the inspector. A choice
/// is an edit of the same profile as the inspector's, with the same undo step.
/// </summary>
internal sealed class PrintMarginGallery
{
    private const int MostColumns = 3;

    private readonly Func<PrintProfileEditor> _editor;
    private readonly TextBlock _current = Text( "", StudioClasses.Muted );
    private readonly UniformGrid _presets = new()
    {
        Name = "PrintMarginPresets",
        Classes = { StudioClasses.GalleryGrid }
    };

    private readonly StackPanel _panel;

    /// <param name="editor">The editor of the open project's profile.</param>
    /// <param name="custom">The host's button for the command that reveals the edges in the inspector.</param>
    public PrintMarginGallery( Func<PrintProfileEditor> editor, Button custom )
    {
        _editor = editor;
        Flyout = new()
        {
            Placement = PlacementMode.BottomEdgeAlignedLeft,
            FlyoutPresenterClasses = { StudioClasses.GalleryFlyout }
        };
        Flyout.Opening += ( _, _ ) => Show();
        custom.Click += ( _, _ ) => Flyout.Hide();
        var note = WrappedText( PrintSetupText.PrintMarginNote );
        note.Classes.Add( StudioClasses.Muted );
        Flyout.Content = _panel = new()
        {
            Classes = { StudioClasses.GalleryPanel },
            Children =
            {
                new StackPanel
                {
                    Classes = { StudioClasses.GalleryHeader },
                    Children = { Text( PrintSetupText.PrintCommandMargins, StudioClasses.Strong ), _current }
                },
                new ScrollViewer
                {
                    Classes = { StudioClasses.GalleryScroll },
                    Content = _presets
                },
                note,
                new Border
                {
                    Classes = { StudioClasses.GalleryFooter },
                    Child = custom
                }
            }
        };
    }

    public Flyout Flyout { get; }

    /// <summary>Lists the presets for the profile as it stands: its unit, its page and the margins it resolves to.</summary>
    private void Show()
    {
        FitWindow();
        var editor = _editor();
        var unit = PrintSettingsPanel.UnitOf( editor.Profile );
        var stated = editor.StatusOf( PrintMargins.SettingKey ).Effective.Value.Text;
        _current.Text = PrintMargins.Find( stated ) is { } margins ? PrintSettingText.Margins( margins, unit ) : stated;
        _presets.Children.Clear();
        _presets.Children.AddRange( PrintMargins.All.Select( preset => Preset( preset, unit, preset.Id == stated ) ) );
    }

    /// <summary>Keeps the gallery inside a narrow window, with as many columns as a preset's width leaves room for.</summary>
    private void FitWindow()
    {
        var preset = StudioLayout.Number( "PrintMargins.PresetWidth" );
        var width = MostColumns * preset;
        if ( Flyout.Target is { } target && TopLevel.GetTopLevel( target ) is { } window )
        {
            width = Math.Min( width, Math.Max( window.ClientSize.Width - 2 * StudioLayout.Number( "PrintMargins.WindowInset" ), 0 ) );
        }

        _panel.Width = width;
        _presets.Columns = Math.Clamp( ( int ) ( width / preset ), 1, MostColumns );
    }

    private Button Preset( PrintMarginPreset preset, PaperUnit unit, bool current )
    {
        var row = MarginPicker.MarginRow( preset, unit, () => PrintPageSizes.Trim( _editor().Profile ) );
        row.ColumnDefinitions.Add( new( GridLength.Auto ) );
        Place( row, new Border
        {
            Child = Glyph( "accept" ),
            IsVisible = current
        }, 0, 2 );
        var button = new Button
        {
            Tag = preset.Id,
            Content = row,
            Classes =
            {
                StudioClasses.Command, StudioClasses.GalleryListAction, StudioClasses.LayoutChoice
            }
        };
        button.Classes.Set( StudioClasses.Selected, current );
        Describe( button, PrintSettingText.Margins( preset, unit ) );
        button.Click += ( _, _ ) =>
        {
            Flyout.Hide();
            _editor().Edit( PrintMargins.SettingKey, PrintSettingValue.Of( preset.Id ) );
        };
        return button;
    }
}
