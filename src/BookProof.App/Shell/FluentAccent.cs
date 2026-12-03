using Avalonia.Styling;
using Avalonia.Themes.Fluent;

namespace Vipl.BookProof.App.Shell;

/// <summary>
/// Gives Fluent controls that have no Studio style (sliders, tree and list selection, check marks, focus borders) the
/// accent of the palette in use. Fluent keeps a palette for Light and for Dark only; a Studio palette that inherits one
/// of them gets, the first time it is shown, a replacement for every Fluent brush drawn in that accent.
/// </summary>
internal static class FluentAccent
{
    private const string AccentKey = "Studio.Accent";

    // The accent and the shades Fluent derives from it, in the order both families are read.
    private static readonly string[] ShadeKeys =
    [
        "SystemAccentColor", "SystemAccentColorDark1", "SystemAccentColorDark2", "SystemAccentColorDark3", "SystemAccentColorLight1", "SystemAccentColorLight2", "SystemAccentColorLight3"
    ];

    /// <summary>Applies the accents now and prepares each other palette when the application first requests it.</summary>
    internal static void Follow( Application app )
    {
        if ( app.Styles.OfType<FluentTheme>().FirstOrDefault() is not { } fluent )
            return;
        foreach ( var brightness in new[] { ThemeVariant.Light, ThemeVariant.Dark } )
        {
            if ( Accent( app, brightness ) is { } accent )
            {
                fluent.Palettes[ brightness ] = new ColorPaletteResources
                {
                    Accent = accent
                };
            }
        }

        Prepare( app, fluent );
        app.PropertyChanged += ( _, change ) =>
        {
            if ( change.Property == Application.RequestedThemeVariantProperty )
            {
                Prepare( app, fluent );
            }
        };
    }

    private static Color? Accent( Application app, ThemeVariant palette ) =>
        app.TryGetResource( AccentKey, palette, out var value ) && value is ISolidColorBrush accent ? accent.Color : null;

    /// <summary>Replaces, for the requested Studio palette, the Fluent brushes that its brightness draws in the accent family.</summary>
    private static void Prepare( Application app, FluentTheme fluent )
    {
        var palette = app.RequestedThemeVariant;
        if ( palette is null || palette == ThemeVariant.Default || palette == ThemeVariant.Light || palette == ThemeVariant.Dark || app.Resources.ThemeDictionaries.ContainsKey( palette ) )
            return;
        if ( Accent( app, palette ) is not { } accent )
            return;

        var brightness = StudioThemes.IsDark( palette ) ? ThemeVariant.Dark : ThemeVariant.Light;
        var shades = new ColorPaletteResources
        {
            Accent = accent
        };
        var inherited = Family( key => app.TryGetResource( key, brightness, out var value ) ? value : null );
        var own = Family( key => shades.TryGetResource( key, null, out var value ) ? value : null );
        var replacements = new ResourceDictionary();
        foreach ( var key in BrushKeys( fluent.Resources, brightness ).Distinct() )
        {
            if ( !app.TryGetResource( key, brightness, out var value ) || value is not ISolidColorBrush brush )
                continue;
            var shade = Array.IndexOf( inherited, Opaque( brush.Color ) );
            // A brush the palette already defines itself is not an inherited one.
            if ( shade < 0 || !Distinctive( inherited, shade ) || own[ shade ] is not { } color || app.TryGetResource( key, palette, out var defined ) && !ReferenceEquals( defined, value ) )
                continue;
            replacements[ key ] = new SolidColorBrush( Color.FromArgb( brush.Color.A, color.R, color.G, color.B ), brush.Opacity );
        }

        foreach ( var ( key, color ) in ShadeKeys.Zip( own ) )
        {
            replacements[ key ] = color;
        }
        app.Resources.ThemeDictionaries[ palette ] = replacements;
    }

    private static Color?[] Family( Func<string, object?> read ) => [ .. ShadeKeys.Select( key => read( key ) is Color color ? Opaque( color ) : ( Color? ) null ) ];

    /// <summary>
    /// Whether a shade identifies an accent brush: a shade clipped to white or black, or equal to another shade, is also
    /// the color of ordinary brushes, which must keep their color.
    /// </summary>
    private static bool Distinctive( Color?[] family, int shade ) =>
        family[ shade ] is { } color && color != Colors.White && color != Colors.Black && family.Count( other => other == color ) == 1;

    private static Color Opaque( Color color ) => Color.FromRgb( color.R, color.G, color.B );

    /// <summary>The named resources of a dictionary, of what it merges and of its dictionaries for one brightness.</summary>
    private static IEnumerable<string> BrushKeys( IResourceProvider provider, ThemeVariant brightness )
    {
        if ( provider is not IResourceDictionary dictionary )
        {
            yield break;
        }
        foreach ( var key in dictionary.Keys.OfType<string>() )
        {
            yield return key;
        }

        // Fluent files its light resources under Default.
        ThemeVariant[] names = brightness == ThemeVariant.Light ? [ ThemeVariant.Light, ThemeVariant.Default ] : [ brightness ];
        var themed = names
            .Where( dictionary.ThemeDictionaries.ContainsKey )
            .Select( name => ( IResourceProvider ) dictionary.ThemeDictionaries[ name ] );
        var nested = dictionary.MergedDictionaries.Concat( themed );
        foreach ( var key in nested.SelectMany( inner => BrushKeys( inner, brightness ) ) )
        {
            yield return key;
        }
    }
}
