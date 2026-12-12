using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.Ribbon;

namespace Vipl.BookProof.App.Shell.Ribbon;

/// <summary>
/// The Automation workspace's own ribbon (#598, the V17 reference): Plan (the Automation panel, plan file import and export)
/// and Run (the dry run of the plan and Apply of its chosen stages). Stages are edited in the panel; every command keeps the
/// refusals of the session's guarded automation path.
/// </summary>
internal static class AutomationRibbon
{
    internal static void Register( IServiceCollection services )
    {
        services.AddSingleton( new RibbonPage( StudioRibbonTab.Automation, 150, () => UiText.RibbonAutomation ) );
        services.AddRibbonGroup( StudioRibbonTab.Automation,
            "plan",
            10,
            () => new( UiText.RibbonAutomationPlan,
                0,
                new RibbonButton( "panel-automation", UiText.AutomationPanel, "panels", RibbonCommandSize.Large ),
                new RibbonColumn( new RibbonButton( AutomationCommands.Import, UiText.AutomationImport, "download", RibbonCommandSize.Small ), new RibbonButton( AutomationCommands.Export, UiText.AutomationExport, "upload", RibbonCommandSize.Small ) ) ) );
        services.AddRibbonGroup( StudioRibbonTab.Automation,
            "run",
            20,
            () => new( UiText.RibbonAutomationRun,
                0,
                new RibbonButton( AutomationCommands.DryRun, UiText.AutomationDryRun, "skip", RibbonCommandSize.Large, Primary: true ),
                new RibbonColumn( new RibbonButton( AutomationCommands.Apply, UiText.AutomationApply, "apply-next", RibbonCommandSize.Small ) ) ) );
    }
}
