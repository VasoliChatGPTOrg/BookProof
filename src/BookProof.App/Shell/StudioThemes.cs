using Avalonia.Platform;
using Avalonia.Styling;

namespace Vipl.BookProof.App.Shell;

/// <summary>
/// The Studio theme variants. The high-contrast variants inherit Fluent's Light or Dark resources and replace every
/// Studio token with maximum-contrast ink, surfaces, borders and focus color, as the operating system requests.
/// </summary>
internal static class StudioThemes
{
    public static ThemeVariant Graphite { get; } = new( nameof( Graphite ), ThemeVariant.Dark );
    public static ThemeVariant WarmLight { get; } = new( nameof( WarmLight ), ThemeVariant.Light );

    internal static readonly ( string Command, AppearancePreference Preference )[] Choices =
    [
        ( "theme-dark", AppearancePreference.Dark ), ( "theme-light", AppearancePreference.Light ),
        ( "theme-graphite", AppearancePreference.Graphite ), ( "theme-warm-light", AppearancePreference.WarmLight ),
        ( "theme-system", AppearancePreference.System )
    ];

    public static ThemeVariant HighContrastLight { get; } = new( "HighContrastLight", ThemeVariant.Light );
    public static ThemeVariant HighContrastDark { get; } = new( "HighContrastDark", ThemeVariant.Dark );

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
                AppearancePreference.Graphite => Graphite,
                AppearancePreference.WarmLight => WarmLight,
                _ => ThemeVariant.Default
            };
        }

        var dark = preference is AppearancePreference.Dark or AppearancePreference.Graphite || preference == AppearancePreference.System && platform.ThemeVariant == PlatformThemeVariant.Dark;
        return dark ? HighContrastDark : HighContrastLight;
    }
}
