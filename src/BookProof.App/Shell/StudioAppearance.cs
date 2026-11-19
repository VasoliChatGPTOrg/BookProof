using System.Text.Json;
using Avalonia.Styling;

namespace BookProof.App.Shell;

public enum AppearancePreference
{
    System, Light, Dark
}

/// <summary>
/// Persists the chosen appearance at one settings path. The application's requested theme variant is the only
/// copy of the current preference, so every workspace reads and changes the same application-wide theme.
/// Native Default tracks OS appearance changes; paths never need recoloring.
/// </summary>
internal sealed class StudioAppearance( string settingsPath )
{
    internal static string DefaultSettingsPath { get; } = Path.Combine( Environment.GetFolderPath( Environment.SpecialFolder.LocalApplicationData ), "BookProof", "appearance.json" );

    internal static AppearancePreference Current
    {
        get
        {
            var variant = Application.Current?.RequestedThemeVariant;
            return ThemeVariant.Light.Equals( variant ) ? AppearancePreference.Light : ThemeVariant.Dark.Equals( variant ) ? AppearancePreference.Dark : AppearancePreference.System;
        }
    }

    internal string SettingsPath => settingsPath;

    /// <summary>Shows the saved preference, or System when none is saved or it cannot be read.</summary>
    internal void Load()
    {
        var preference = AppearancePreference.System;
        try
        {
            if ( File.Exists( settingsPath ) )
            {
                preference = JsonSerializer.Deserialize<AppearancePreference>( File.ReadAllText( settingsPath ) );
            }

            if ( !Enum.IsDefined( preference ) )
            {
                preference = AppearancePreference.System;
            }
        }
        catch ( Exception ex ) when ( ex is IOException or JsonException or UnauthorizedAccessException )
        {
        }
        Show( preference );
    }

    /// <summary>Saves the preference atomically and shows it.</summary>
    internal void Choose( AppearancePreference preference )
    {
        Validate( preference );
        Directory.CreateDirectory( Path.GetDirectoryName( settingsPath )! );
        var temporary = settingsPath + "." + Guid.NewGuid().ToString( "N" ) + ".tmp";
        try
        {
            File.WriteAllText( temporary, JsonSerializer.Serialize( preference ) );
            File.Move( temporary, settingsPath, true );
        }
        finally
        {
            if ( File.Exists( temporary ) )
            {
                File.Delete( temporary );
            }
        }
        Show( preference );
    }

    /// <summary>Shows a preference for the whole application without saving it.</summary>
    internal static void Show( AppearancePreference preference )
    {
        Validate( preference );
        if ( Application.Current is { } app )
        {
            app.RequestedThemeVariant = preference switch
            {
                AppearancePreference.Light => ThemeVariant.Light,
                AppearancePreference.Dark => ThemeVariant.Dark,
                _ => ThemeVariant.Default
            };
        }
    }

    private static void Validate( AppearancePreference preference )
    {
        if ( !Enum.IsDefined( preference ) )
        {
            throw new ArgumentOutOfRangeException( nameof( preference ) );
        }
    }
}
