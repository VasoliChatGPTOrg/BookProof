namespace Vipl.BookProof.Preferences;

/// <summary>Locates the active user's settings so modules can keep their own preferences alongside them.</summary>
public interface IWorkspacePreferences
{
    string SettingsPath { get; }

    string PathFor( string fileName ) => Path.Combine( Path.GetDirectoryName( SettingsPath )!, fileName );
}
