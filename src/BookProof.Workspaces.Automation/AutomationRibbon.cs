using Vipl.BookProof.Core;
using Vipl.BookProof.Ribbon;

namespace Vipl.BookProof.Workspaces.Automation;

/// <summary>
/// The Automation workspace's own ribbon (#598, the V17 reference): Plan (the Automation panel, plan file import and export)
/// and Run (the dry run of the plan and Apply of its chosen stages). Stages are edited in the panel; every command keeps the
/// refusals of the session's guarded automation path.
/// </summary>
internal static class AutomationRibbon
{
    internal static WorkspaceRibbon Create( Func<string, string> text )
    {
        const StudioRibbonTab tab = StudioRibbonTab.Automation;
        return new( new( tab, 150, () => text( "RibbonAutomation" ) ),
            new RibbonSection( tab, "plan", 10, Plan ),
            new RibbonSection( tab, "run", 20, Run ) );

        RibbonGroupContent Plan() => new( text( "RibbonAutomationPlan" ),
            0,
            new RibbonButton( "panel-automation", text( "AutomationPanel" ), "panels", RibbonCommandSize.Large ),
            new RibbonColumn( new RibbonButton( "automation-import", text( "AutomationImport" ), "download", RibbonCommandSize.Small ),
                new RibbonButton( "automation-export", text( "AutomationExport" ), "upload", RibbonCommandSize.Small ) ) );

        RibbonGroupContent Run() => new( text( "RibbonAutomationRun" ),
            0,
            new RibbonButton( "automation-dry-run", text( "AutomationDryRun" ), "skip", RibbonCommandSize.Large, Primary: true ),
            new RibbonColumn( new RibbonButton( "automation-apply", text( "AutomationApply" ), "apply-next", RibbonCommandSize.Small ) ) );
    }
}
