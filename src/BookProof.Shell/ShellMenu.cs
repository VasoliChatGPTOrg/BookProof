using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.Ribbon;
using Vipl.BookProof.Shell.Routing;

namespace Vipl.BookProof.Shell;

/// <summary>The shared project menu. The active edition supplies commands and determines which entries are visible.</summary>
internal static class ShellMenu
{
    internal static void Register( IServiceCollection services )
    {
        Section( "project",
            10,
            () => ShellText.Project,
            ( ProjectLifecycleCommands.Create, 10, () => ShellText.NewProject ),
            ( ProjectFileCommands.OpenProject, 20, () => ShellText.OpenProject ),
            ( ProjectFileCommands.Revision, 30, () => ShellText.OpenEpub ),
            ( ProjectLifecycleCommands.Close, 40, () => ShellText.CloseProject ) );

        Section( "save",
            20,
            () => ShellText.MenuSaveAndExport,
            ( ProjectFileCommands.Save, 10, () => ShellText.SaveProject ),
            ( ProjectLifecycleCommands.SaveAs, 20, () => ShellText.SaveProjectAs ),
            ( ProjectLifecycleCommands.SaveCopy, 25, () => ShellText.SaveProjectCopy ),
            ( ProjectFileCommands.Export, 30, () => ControlsText.ExportEPUB ),
            ( ProjectFileCommands.ExportXhtml, 40, () => ShellText.ExportXhtml ) );

        Section( "sources", 30, () => ShellText.MenuSources,
            ( ProjectFileCommands.Original, 10, () => ShellText.OpenOriginalBook ),
            ( ProjectFileCommands.Pdf, 20, () => ShellText.OpenOriginalPDF ) );

        Section( "application",
            40,
            () => ShellText.MenuApplication,
            ( ProjectLifecycleCommands.Properties, 10, () => ShellText.ProjectProperties ),
            ( ProjectLifecycleCommands.Revert, 20, () => ShellText.RevertProject ),
            ( ApplicationMenuSection.Settings, 30, () => ShellText.Settings ) );

        RegisterSettings( services );
        return;

        void Section( string id, int order, Func<string> caption, params ( string Command, int Order, Func<string> Label )[] items )
        {
            services.AddSingleton( new ApplicationMenuSection( id, order, caption ) );
            foreach ( var ( command, rank, label ) in items )
            {
                services.AddSingleton( new MenuPlacement( id, command, rank, label ) );
            }
        }
    }

    private static void RegisterSettings( IServiceCollection services )
    {
        services.AddSingleton( new MenuPlacement( ApplicationMenuSection.Settings, "theme-light", 10, () => ControlsText.Format( ShellText.SettingsChoice, ShellText.Theme, ControlsText.Light ) ) );
        services.AddSingleton( new MenuPlacement( ApplicationMenuSection.Settings, "theme-dark", 20, () => ControlsText.Format( ShellText.SettingsChoice, ShellText.Theme, ControlsText.Dark ) ) );
        services.AddSingleton( new MenuPlacement( ApplicationMenuSection.Settings, "theme-system", 30, () => ControlsText.Format( ShellText.SettingsChoice, ShellText.Theme, ShellText.System ) ) );
        services.AddSingleton( new MenuPlacement( ApplicationMenuSection.Settings, AppearanceCommands.InterfaceLanguages, 40, () => ShellText.ChooseInterfaceLanguage ) );
        services.AddSingleton( new MenuPlacement( ApplicationMenuSection.Settings, ShellModule.AssistantPrivacy, 70, () => ShellText.AssistantPrivacy ) );
        services.AddSingleton( new MenuPlacement( ApplicationMenuSection.Settings, "document-view-preferences", 80, () => ShellText.DocumentViewPreferences ) );
    }
}
