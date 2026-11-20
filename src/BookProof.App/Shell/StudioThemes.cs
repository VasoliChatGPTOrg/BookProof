using Avalonia.Platform;
using Avalonia.Styling;

namespace BookProof.App.Shell;

/// <summary>
/// The Studio theme variants. The high-contrast variants inherit Fluent's Light or Dark resources and replace every
/// Studio token with maximum-contrast ink, surfaces, borders and focus color, as the operating system requests.
/// </summary>
internal static class StudioThemes
{
    internal static ThemeVariant HighContrastLight { get; } = new( "HighContrastLight", ThemeVariant.Light );
    internal static ThemeVariant HighContrastDark { get; } = new( "HighContrastDark", ThemeVariant.Dark );

    internal static bool IsHighContrast( ThemeVariant? variant ) => HighContrastLight.Equals( variant ) || HighContrastDark.Equals( variant );

    internal static bool IsDark( ThemeVariant? variant ) => ThemeVariant.Dark.Equals( variant ) || ThemeVariant.Dark.Equals( variant?.InheritVariant );

    /// <summary>
    /// The variant for a preference under the platform's colors. Without a high-contrast request Light and Dark are
    /// explicit and System is native Default, which tracks the OS; with one, the high-contrast variant follows the
    /// chosen brightness, or the OS brightness for System.
    /// </summary>
    internal static ThemeVariant Variant( AppearancePreference preference, PlatformColorValues? platform )
    {
        if ( platform is not { ContrastPreference: ColorContrastPreference.High } )
        {
            return preference switch
            {
                AppearancePreference.Light => ThemeVariant.Light,
                AppearancePreference.Dark => ThemeVariant.Dark,
                _ => ThemeVariant.Default
            };
        }

        var dark = preference == AppearancePreference.Dark || preference == AppearancePreference.System && platform.ThemeVariant == PlatformThemeVariant.Dark;
        return dark ? HighContrastDark : HighContrastLight;
    }
}
