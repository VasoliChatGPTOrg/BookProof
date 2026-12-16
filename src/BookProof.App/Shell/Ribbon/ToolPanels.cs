using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.Formatting.Localization;
using Vipl.BookProof.Proofing.Localization;
using Vipl.BookProof.Ribbon;

namespace Vipl.BookProof.App.Shell.Ribbon;

/// <summary>Default panel owners and their actions. Removing an owner leaves its saved slot intact.</summary>
internal static class ToolPanels
{
    internal static void Register( IServiceCollection services )
    {
        services.AddSingleton( new PanelDefinition( "styles", () => FormattingText.Styles ) );
        services.AddSingleton( new PanelPlacement( "styles", "new-style", 10, () => FormattingText.NewStyle, "plus" ) );
        services.AddSingleton( new PanelPlacement( "styles", "modify-style", 20, () => UiText.ModifyStyle, "edit" ) );
        services.AddSingleton( new PanelPlacement( "styles", "stylesheet", 30, () => FormattingText.Stylesheet, "stylesheet" ) );

        services.AddSingleton( new PanelDefinition( "source", () => UiText.RibbonSourceEditor ) );
        services.AddSingleton( new PanelPlacement( "source", "view-code", 10, () => UiText.RibbonEditHtml, "code" ) );
        services.AddSingleton( new PanelPlacement( "source", "drafts", 20, () => UiText.RibbonDrafts, "draft" ) );

        RegisterProofing( services );

        services.AddSingleton( new PanelDefinition( "bookmarks", () => ReadingText.RibbonBookmarks ) );
        services.AddSingleton( new PanelDefinition( "history", () => ShellText.History ) );
        services.AddSingleton( new PanelDefinition( "notes", () => NavigationText.RibbonNotes ) );
        services.AddSingleton( new PanelDefinition( "annotations", () => ReadingText.RibbonAnnotations ) );
        services.AddSingleton( new PanelDefinition( "publication", () => UiText.RibbonPublication ) );
        services.AddSingleton( new PanelDefinition( "automation", () => UiText.AutomationPanel ) );

        services.AddSingleton( provider => new ToolPanelLayout(
            provider.GetServices<PanelDefinition>(),
            provider.GetServices<PanelPlacement>(),
            StudioCommandCatalog.Definitions.Select( command => command.Id ).ToHashSet( StringComparer.Ordinal ),
            id => UiText.Format( UiText.InvalidPanelRegistration, id ) ) );
    }

    private static void RegisterProofing( IServiceCollection services )
    {
        services.AddSingleton( new PanelDefinition( "issues", () => UiText.RibbonIssues ) );
        services.AddSingleton( new PanelPlacement( "issues", "proof-check", 10 ) );
        services.AddSingleton( new PanelPlacement( "issues", "replace-proof-issue", 20 ) );
        services.AddSingleton( new PanelPlacement( "issues", "replace-all-proof", 30 ) );
        services.AddSingleton( new PanelPlacement( "issues", "replace-listed-proof", 40 ) );
        services.AddSingleton( new PanelPlacement( "issues", "ignore-once", 50 ) );
        services.AddSingleton( new PanelPlacement( "issues", "ignore-all", 60 ) );
        services.AddSingleton( new PanelPlacement( "issues", "add-project-word", 70 ) );
        services.AddSingleton( new PanelPlacement( "issues", "add-personal-word", 80 ) );

        services.AddSingleton( new PanelDefinition( "dictionaries", () => ProofingText.RibbonDictionaries ) );
        services.AddSingleton( new PanelPlacement( "dictionaries", "manage-dictionaries", 10, () => ProofingText.RibbonManageDictionaries, "dictionary" ) );
        services.AddSingleton( new PanelPlacement( "dictionaries", "import-dictionary", 20, () => ControlsText.RibbonImport, "download" ) );
        services.AddSingleton( new PanelPlacement( "dictionaries", "export-dictionary", 30, () => ControlsText.RibbonExport, "upload" ) );
    }
}
