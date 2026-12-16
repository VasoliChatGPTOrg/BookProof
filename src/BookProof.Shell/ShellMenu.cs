using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.Ribbon;

namespace Vipl.BookProof.Shell;

/// <summary>The shared project menu. The active edition supplies commands and determines which entries are visible.</summary>
internal static class ShellMenu
{
    internal static void Register( IServiceCollection services )
    {
        services.AddSingleton( new ApplicationMenuSection( "project", 10, () => ShellText.Project ) );
        services.AddSingleton( new MenuPlacement( "project", "new-project", 10, () => ShellText.NewProject ) );
        services.AddSingleton( new MenuPlacement( "project", "open-project", 20, () => ShellText.OpenProject ) );
        services.AddSingleton( new MenuPlacement( "project", "open-revision", 30, () => ShellText.OpenEpub ) );
        services.AddSingleton( new MenuPlacement( "project", "close-project", 40, () => ShellText.CloseProject ) );

        services.AddSingleton( new ApplicationMenuSection( "save", 20, () => ShellText.MenuSaveAndExport ) );
        services.AddSingleton( new MenuPlacement( "save", "save", 10, () => ShellText.SaveProject ) );
        services.AddSingleton( new MenuPlacement( "save", "save-project-as", 20, () => ShellText.SaveProjectAs ) );
        services.AddSingleton( new MenuPlacement( "save", "export", 30, () => ControlsText.ExportEPUB ) );

        services.AddSingleton( new ApplicationMenuSection( "sources", 30, () => ShellText.MenuSources ) );
        services.AddSingleton( new MenuPlacement( "sources", "open-original", 10, () => ShellText.OpenOriginalBook ) );
        services.AddSingleton( new MenuPlacement( "sources", "open-pdf", 20, () => ShellText.OpenOriginalPDF ) );

        services.AddSingleton( new ApplicationMenuSection( "application", 40, () => ShellText.MenuApplication ) );
        services.AddSingleton( new MenuPlacement( "application", "project-properties", 10, () => ShellText.ProjectProperties ) );
        services.AddSingleton( new MenuPlacement( "application", "revert-project", 20, () => ShellText.RevertProject ) );
        services.AddSingleton( new MenuPlacement( "application", ApplicationMenuSection.Settings, 30, () => ShellText.Settings ) );

        RegisterSettings( services );
    }

    private static void RegisterSettings( IServiceCollection services )
    {
        services.AddSingleton( new MenuPlacement( ApplicationMenuSection.Settings, "theme-light", 10, () => ControlsText.Format( ShellText.SettingsChoice, ShellText.Theme, ControlsText.Light ) ) );
        services.AddSingleton( new MenuPlacement( ApplicationMenuSection.Settings, "theme-dark", 20, () => ControlsText.Format( ShellText.SettingsChoice, ShellText.Theme, ControlsText.Dark ) ) );
        services.AddSingleton( new MenuPlacement( ApplicationMenuSection.Settings, "theme-system", 30, () => ControlsText.Format( ShellText.SettingsChoice, ShellText.Theme, ShellText.System ) ) );
        services.AddSingleton( new MenuPlacement( ApplicationMenuSection.Settings, "interface-language-system", 40, () => ControlsText.Format( ShellText.SettingsChoice, ShellText.InterfaceLanguageTitle, ShellText.System ) ) );
        services.AddSingleton( new MenuPlacement( ApplicationMenuSection.Settings, "interface-language-english", 50, () => ControlsText.Format( ShellText.SettingsChoice, ShellText.InterfaceLanguageTitle, ShellText.EnglishLanguageName ) ) );
        services.AddSingleton( new MenuPlacement( ApplicationMenuSection.Settings, "interface-language-serbian", 60, () => ControlsText.Format( ShellText.SettingsChoice, ShellText.InterfaceLanguageTitle, ShellText.SerbianLanguageName ) ) );
        services.AddSingleton( new MenuPlacement( ApplicationMenuSection.Settings, "interface-language-serbian-cyrillic", 70, () => ControlsText.Format( ShellText.SettingsChoice, ShellText.InterfaceLanguageTitle, ShellText.SerbianCyrillicLanguageName ) ) );
        services.AddSingleton( new MenuPlacement( ApplicationMenuSection.Settings, "document-view-preferences", 80, () => ShellText.DocumentViewPreferences ) );
    }
}
