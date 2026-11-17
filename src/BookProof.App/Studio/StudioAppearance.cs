using System.Text.Json;
using Avalonia;
using Avalonia.Styling;

namespace BookProof.App;

public enum AppearancePreference
{
    System, Light, Dark
}

/// <summary>Native Default tracks OS appearance changes; paths never need recoloring.</summary>
public static class StudioAppearance
{
    public static string SettingsPath
    {
        get; set;
    } = Path.Combine( Environment.GetFolderPath( Environment.SpecialFolder.LocalApplicationData ), "BookProof", "appearance.json" );
    public static AppearancePreference Current
    {
        get; private set;
    } = AppearancePreference.System;
    public static void Load( )
    {
        var preference = AppearancePreference.System;
        try
        {
            if ( File.Exists( SettingsPath ) )
            {
                preference = JsonSerializer.Deserialize<AppearancePreference>( File.ReadAllText( SettingsPath ) );
            }

            if ( ! Enum.IsDefined( preference ) )
            {
                preference = AppearancePreference.System;
            }
        }
        catch ( Exception ex ) when ( ex is IOException or JsonException or UnauthorizedAccessException )
        {
        }
        Apply( preference, false );
    }
    public static void Apply( AppearancePreference preference, bool persist = true )
    {
        if ( ! Enum.IsDefined( preference ) )
        {
            throw new ArgumentOutOfRangeException( nameof( preference ) );
        }

        if ( persist )
        {
            Directory.CreateDirectory( Path.GetDirectoryName( SettingsPath ) ! );
            var temporary = SettingsPath + "." + Guid.NewGuid( ).ToString( "N" ) + ".tmp";
            try
            {
                File.WriteAllText( temporary, JsonSerializer.Serialize( preference ) );
                File.Move( temporary, SettingsPath, true );
            }
            finally
            {
                if ( File.Exists( temporary ) )
                {
                    File.Delete( temporary );
                }
            }
        }
        Current = preference;
        if ( Application.Current is { } app )
        {
            app.RequestedThemeVariant = preference switch
            {
                AppearancePreference.Light=>ThemeVariant.Light,
                AppearancePreference.Dark=>ThemeVariant.Dark,
                _=>ThemeVariant.Default
            };
        }
    }
}
