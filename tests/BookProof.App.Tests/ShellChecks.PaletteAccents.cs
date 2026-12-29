using Avalonia.Controls.Primitives;
using Avalonia.Media;
using Avalonia.Styling;

namespace Vipl.BookProof.App.Tests;

public sealed partial class ShellChecks
{
    // Active and successful states must be told apart by hue, not only by lightness.
    private const double MinimumAccentSuccessHueDistance = 40;

    // Fluent resources that paint the accent on controls without a Studio style of their own.
    private static readonly string[] AccentPaintedResources =
    [
        "SliderThumbBackground", "SliderTrackValueFill", "TreeViewItemBackgroundSelected", "CheckBoxCheckBackgroundFillChecked",
        "RadioButtonOuterEllipseCheckedFill", "ToggleSwitchFillOn", "TextControlBorderBrushFocused", "ComboBoxItemBackgroundSelected",
        "ListViewItemBackgroundSelected", "SystemControlHighlightAccentBrush", "SystemControlForegroundAccentBrush", "SystemControlHighlightListAccentLowBrush"
    ];

    private static readonly string[] AccentColorKeys =
    [
        "SystemAccentColor", "SystemAccentColorDark1", "SystemAccentColorDark2", "SystemAccentColorDark3", "SystemAccentColorLight1", "SystemAccentColorLight2", "SystemAccentColorLight3"
    ];

    private static double Hue( Color color )
    {
        double red = color.R, green = color.G, blue = color.B;
        var high = Math.Max( red, Math.Max( green, blue ) );
        var span = high - Math.Min( red, Math.Min( green, blue ) );
        if ( span == 0 )
            return 0;
        var sector = high == red ? ( green - blue ) / span % 6 : high == green ? ( blue - red ) / span + 2 : ( red - green ) / span + 4;
        return ( sector * 60 + 360 ) % 360;
    }

    [ AvaloniaFact( DisplayName = "Every palette paints default sliders, selections and check marks with its own accent, keeps active apart from success and follows a theme change at once" ) ]
    public void PaletteAccents()
    {
        var studio = OpenRevision( Sample( "revision.epub" ) );
        var dialog = Track( new Window
        {
            Classes = { "studio" }
        } );
        dialog.Show( studio );
        var seen = new HashSet<Color>();
        foreach ( var variant in ShowPalettes( studio, dialog ) )
        {
            var accent = Palette( "Studio.Accent" );
            Assert.True( studio.ActualThemeVariant == variant && seen.Add( accent ), $"{variant}: the palette has no accent of its own" );

            // The accent family is the palette's: the base is the accent and every shade is defined and differs from it.
            var family = AccentColorKeys.Select( key => studio.FindResource( studio.ActualThemeVariant, key ) as Color? ).ToArray();
            Assert.True( family.All( color => color is not null ) && family[ 0 ] == accent && family.Skip( 1 ).All( color => color != accent ),
                $"{variant}: the accent shades are not the palette's: " + string.Join( ", ", family ) );
            var shades = family.Select( color => ( color!.Value.R, color.Value.G, color.Value.B ) ).ToHashSet();

            // Default controls resolve their accent paint inside that family, in the main window and in a dialog.
            foreach ( var host in new[] { studio, dialog } )
            {
                var painted = AccentPaintedResources
                    .Select( key => ( Key: key, Brush: host.FindResource( host.ActualThemeVariant, key ) as ISolidColorBrush ) )
                    .Where( entry => entry.Brush is not null )
                    .ToArray();
                var foreign = painted
                    .Where( entry => !shades.Contains( ( entry.Brush!.Color.R, entry.Brush.Color.G, entry.Brush.Color.B ) ) )
                    .Select( entry => $"{entry.Key} {entry.Brush!.Color}" )
                    .ToArray();
                Assert.True( painted.Length >= AccentPaintedResources.Length / 2 && foreign.Length == 0, $"{variant}: {painted.Length} accent resources, outside the palette: " + string.Join( "; ", foreign ) );
            }

            // The zoom slider is such a control: its thumb is drawn in the palette's accent.
            var thumb = studio.ZoomSlider.GetVisualDescendants().OfType<Thumb>().First();
            Assert.True( thumb.Background is ISolidColorBrush fill && shades.Contains( ( fill.Color.R, fill.Color.G, fill.Color.B ) ),
                $"{variant}: the zoom slider thumb is {thumb.Background}" );

            if ( !StudioThemes.IsHighContrast( variant ) )
            {
                var distance = Math.Abs( Hue( accent ) - Hue( Palette( "Studio.Success" ) ) );
                Assert.True( Math.Min( distance, 360 - distance ) >= MinimumAccentSuccessHueDistance, $"{variant}: active and success differ by only {Math.Min( distance, 360 - distance ):0}° of hue" );
            }

            continue;

            Color Palette( string key ) => studio.FindResource( studio.ActualThemeVariant, key ) is ISolidColorBrush brush ? brush.Color : throw new InvalidOperationException( $"{variant}: {key} is not a brush" );
        }

        dialog.Close();
        studio.CloseTestSession();
    }

    /// <summary>Shows the windows in every palette in turn, high contrast included, and restores the requested one afterwards.</summary>
    private static IEnumerable<ThemeVariant> ShowPalettes( params Window[] windows )
    {
        var requested = Application.Current!.RequestedThemeVariant;
        try
        {
            ThemeVariant[] variants = [ ThemeVariant.Light, ThemeVariant.Dark, StudioThemes.Graphite, StudioThemes.WarmLight, StudioThemes.HighContrastDark, StudioThemes.HighContrastLight ];
            foreach ( var variant in variants )
            {
                Application.Current.RequestedThemeVariant = variant;
                Dispatcher.UIThread.RunJobs();
                foreach ( var window in windows )
                {
                    window.UpdateLayout();
                }

                yield return variant;
            }
        }
        finally
        {
            Application.Current.RequestedThemeVariant = requested;
        }
    }
}
