using Avalonia.Markup.Xaml;
using Avalonia.Styling;

namespace Vipl.BookProof.UI.Themes;

/// <summary>Studio theme variants and shared visual styles.</summary>
public sealed class StudioPalette : Styles
{
    // V18 (#709) outlines buttons and toggles on the surface and marks a pressed, open or chosen one with the selection. Fluent fills them with
    // translucent grays, so each of these brushes of Fluent follows a token of the palette.
    private static readonly ( string Token, string[] Brushes )[] FluentBrushes =
    [
        ( "Studio.Surface", [ "ButtonBackground", "ToggleButtonBackground", "ToggleButtonBackgroundDisabled" ] ),
        ( "Studio.Source", [ "ButtonBackgroundPointerOver", "ToggleButtonBackgroundPointerOver", "SplitButtonBackgroundPointerOver" ] ),
        ( "Studio.Selection",
        [
            "ToggleButtonBackgroundPressed", "ToggleButtonBackgroundChecked", "ToggleButtonBackgroundCheckedPointerOver", "ToggleButtonBackgroundCheckedPressed", "SplitButtonBackgroundPressed",
            "ComboBoxBackgroundPressed"
        ] ),
        ( "Studio.SelectedForeground", [ "ToggleButtonForegroundChecked", "ToggleButtonForegroundCheckedPointerOver", "ToggleButtonForegroundCheckedPressed" ] ),
        ( "Studio.Accent", [ "ToggleButtonBorderBrushChecked", "ToggleButtonBorderBrushCheckedPointerOver", "ToggleButtonBorderBrushCheckedPressed" ] ),
        ( "Studio.Border", [ "ButtonBorderBrush", "ButtonBorderBrushPointerOver", "ToggleButtonBorderBrush", "ToggleButtonBorderBrushPointerOver", "ToggleButtonBorderBrushDisabled" ] )
    ];

    public StudioPalette()
    {
        AvaloniaXamlLoader.Load( this );
        foreach ( var palette in Resources.ThemeDictionaries.Values.OfType<IResourceDictionary>() )
        {
            foreach ( var ( token, brushes ) in FluentBrushes )
            {
                // A palette of high contrast states some of them itself.
                foreach ( var brush in brushes.Where( brush => !palette.ContainsKey( brush ) ) )
                {
                    palette[ brush ] = palette[ token ];
                }
            }

            // The arrow of a number that has reached its limit only fades.
            palette[ "RepeatButtonBackgroundDisabled" ] = Brushes.Transparent;
        }
    }
}
