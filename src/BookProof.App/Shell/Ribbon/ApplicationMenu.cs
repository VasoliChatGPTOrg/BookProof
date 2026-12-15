using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.Ribbon;

namespace Vipl.BookProof.App.Shell.Ribbon;

internal static class ApplicationMenu
{
    internal static void Register( IServiceCollection services )
    {
        services.AddSingleton( new ApplicationMenuSection( "project", 10, () => UiText.Project ) );
        services.AddSingleton( new MenuPlacement( "project", "new-project", 10, () => UiText.NewProject ) );
        services.AddSingleton( new MenuPlacement( "project", "open-project", 20, () => UiText.OpenProject ) );
        services.AddSingleton( new MenuPlacement( "project", "open-revision", 30, () => UiText.OpenEpub ) );
        services.AddSingleton( new MenuPlacement( "project", "close-project", 40, () => UiText.CloseProject ) );

        services.AddSingleton( new ApplicationMenuSection( "save", 20, () => UiText.MenuSaveAndExport ) );
        services.AddSingleton( new MenuPlacement( "save", "save", 10, () => UiText.SaveProject ) );
        services.AddSingleton( new MenuPlacement( "save", "save-project-as", 20, () => UiText.SaveProjectAs ) );
        services.AddSingleton( new MenuPlacement( "save", "export", 30, () => ControlsText.ExportEPUB ) );

        services.AddSingleton( new ApplicationMenuSection( "sources", 30, () => UiText.MenuSources ) );
        services.AddSingleton( new MenuPlacement( "sources", "open-original", 10, () => UiText.OpenOriginalBook ) );
        services.AddSingleton( new MenuPlacement( "sources", "open-pdf", 20, () => UiText.OpenOriginalPDF ) );

        services.AddSingleton( new ApplicationMenuSection( "application", 40, () => UiText.MenuApplication ) );
        services.AddSingleton( new MenuPlacement( "application", "project-properties", 10, () => UiText.ProjectProperties ) );
        services.AddSingleton( new MenuPlacement( "application", "revert-project", 20, () => UiText.RevertProject ) );
        services.AddSingleton( new MenuPlacement( "application", ApplicationMenuLayout.Settings, 30, () => UiText.Settings ) );

        services.AddSingleton( new ApplicationMenuSection( "workspace", 50, () => UiText.Workspace ) );
        services.AddSingleton( new MenuPlacement( "workspace", "mode-compare", 10, () => UiText.RibbonStartComparison ) );

        RegisterSettings( services );
        services.AddSingleton( provider => new ApplicationMenuLayout(
            provider.GetServices<ApplicationMenuSection>(),
            provider.GetServices<MenuPlacement>(),
            StudioCommandCatalog.Definitions.Select( command => command.Id ).ToHashSet( StringComparer.Ordinal ),
            id => UiText.Format( UiText.InvalidMenuRegistration, id ) ) );
    }

    private static void RegisterSettings( IServiceCollection services )
    {
        services.AddSingleton( new MenuPlacement( ApplicationMenuLayout.Settings, "theme-light", 10, () => UiText.Format( UiText.SettingsChoice, UiText.Theme, DocumentSurfacesText.Light ) ) );
        services.AddSingleton( new MenuPlacement( ApplicationMenuLayout.Settings, "theme-dark", 20, () => UiText.Format( UiText.SettingsChoice, UiText.Theme, DocumentSurfacesText.Dark ) ) );
        services.AddSingleton( new MenuPlacement( ApplicationMenuLayout.Settings, "theme-system", 30, () => UiText.Format( UiText.SettingsChoice, UiText.Theme, UiText.System ) ) );
        services.AddSingleton( new MenuPlacement( ApplicationMenuLayout.Settings, "interface-language-system", 40, () => UiText.Format( UiText.SettingsChoice, UiText.InterfaceLanguageTitle, UiText.System ) ) );
        services.AddSingleton( new MenuPlacement( ApplicationMenuLayout.Settings, "interface-language-english", 50, () => UiText.Format( UiText.SettingsChoice, UiText.InterfaceLanguageTitle, UiText.EnglishLanguageName ) ) );
        services.AddSingleton( new MenuPlacement( ApplicationMenuLayout.Settings, "interface-language-serbian", 60, () => UiText.Format( UiText.SettingsChoice, UiText.InterfaceLanguageTitle, UiText.SerbianLanguageName ) ) );
        services.AddSingleton( new MenuPlacement( ApplicationMenuLayout.Settings, "interface-language-serbian-cyrillic", 70, () => UiText.Format( UiText.SettingsChoice, UiText.InterfaceLanguageTitle, UiText.SerbianCyrillicLanguageName ) ) );
        services.AddSingleton( new MenuPlacement( ApplicationMenuLayout.Settings, "document-view-preferences", 80, () => UiText.DocumentViewPreferences ) );
        services.AddSingleton( new MenuPlacement( ApplicationMenuLayout.Settings, "source-view-preferences", 90, () => UiText.CodeAndSplitPreferences ) );
    }
}
