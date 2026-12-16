using Avalonia.Platform;
using Avalonia.Styling;

namespace Vipl.BookProof.App.Shell;

public enum AppearancePreference
{
    System, Light, Dark, Graphite, WarmLight
}

/// <summary>
/// Persists the chosen appearance at one settings path. The application's requested theme variant shows the
/// current preference, so every workspace reads and changes the same application-wide theme. Native Default
/// tracks OS appearance changes, an OS high-contrast request selects a high-contrast variant of the preference,
/// and paths never need recoloring.
/// </summary>
internal sealed class StudioAppearance( string settingsPath ) : IWorkspacePreferences
{
    // A high-contrast variant can stand for System or an explicit choice, so the shown preference is kept with it.
    private static AppearancePreference _shownWithHighContrast;

    internal static string DefaultSettingsPath { get; } = Path.Combine( Environment.GetFolderPath( Environment.SpecialFolder.LocalApplicationData ), "BookProof", "appearance.json" );

    internal static AppearancePreference Current
    {
        get
        {
            var variant = Application.Current?.RequestedThemeVariant;
            if ( StudioThemes.IsHighContrast( variant ) )
                return _shownWithHighContrast;
            if ( StudioThemes.Graphite.Equals( variant ) )
                return AppearancePreference.Graphite;
            if ( StudioThemes.WarmLight.Equals( variant ) )
                return AppearancePreference.WarmLight;
            return ThemeVariant.Light.Equals( variant ) ? AppearancePreference.Light : ThemeVariant.Dark.Equals( variant ) ? AppearancePreference.Dark : AppearancePreference.System;
        }
    }

    private readonly PreferenceStore<AppearancePreference> _store = PreferenceStore.Choice( settingsPath, AppearancePreference.System, PreferenceJson.Default.AppearancePreference );

    public string SettingsPath => _store.FilePath;

    /// <summary>The saved preference, or System when none is saved or it cannot be read.</summary>
    internal AppearancePreference Saved => _store.Current;

    internal Task StartLoading() => _store.StartLoading();

    /// <summary>Shows the saved preference.</summary>
    internal void Load() => Show( Saved );

    /// <summary>Saves the preference atomically and shows it.</summary>
    internal void Choose( AppearancePreference preference )
    {
        PreferenceFile.Validate( preference );
        _store.Write( preference );
        Show( preference );
    }

    /// <summary>Shows a preference for the whole application under the platform's current colors without saving it.</summary>
    internal static void Show( AppearancePreference preference ) => Show( preference, Application.Current?.PlatformSettings?.GetColorValues() );

    /// <summary>Shows a preference for the whole application under the given platform colors without saving it.</summary>
    internal static void Show( AppearancePreference preference, PlatformColorValues? platform )
    {
        PreferenceFile.Validate( preference );
        _shownWithHighContrast = preference;
        if ( Application.Current is { } app )
        {
            app.RequestedThemeVariant = StudioThemes.Variant( preference, platform );
        }
    }

    /// <summary>Shows the current preference again whenever the OS changes its colors or contrast request.</summary>
    internal static void FollowPlatform( Application app )
    {
        if ( app.PlatformSettings is { } settings )
        {
            FollowPlatform( settings );
        }
    }

    private static void FollowPlatform( IPlatformSettings settings ) => settings.ColorValuesChanged += ( _, platform ) => PlatformColorsChanged( platform );

    /// <summary>Shows the current preference under the colors and contrast request the OS just reported.</summary>
    internal static void PlatformColorsChanged( PlatformColorValues platform ) => Show( Current, platform );
}
