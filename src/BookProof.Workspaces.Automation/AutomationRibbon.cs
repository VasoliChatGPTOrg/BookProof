using Vipl.BookProof.Ribbon;

namespace Vipl.BookProof.Workspaces.Automation;

/// <summary>
/// The Automation workspace's own ribbon (#598, the V17 reference): Plan (the Automation panel, plan file import and export)
/// and Run (the dry run of the plan, Apply of its chosen stages and the report of the run). Stages are edited in the panel; every command keeps the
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
            new RibbonColumn( Small( "automation-import", "AutomationImport", "download" ), Small( "automation-export", "AutomationExport", "upload" ) ) );

        RibbonGroupContent Run() => new( text( "RibbonAutomationRun" ),
            0,
            new RibbonButton( "automation-dry-run", text( "AutomationDryRun" ), "skip", RibbonCommandSize.Large, Primary: true ),
            new RibbonColumn( Small( "automation-apply", "AutomationApply", "apply-next" ), Small( "automation-report", "AutomationReport", "export-epub" ) ) );

        RibbonButton Small( string id, string titleKey, string icon ) => new( id, text( titleKey ), icon, RibbonCommandSize.Small );
    }
}
