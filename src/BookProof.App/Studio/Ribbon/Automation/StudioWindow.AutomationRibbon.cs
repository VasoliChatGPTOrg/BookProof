namespace Vipl.BookProof.App;

/// <summary>
/// The Automation workspace's own ribbon (#598, the V17 reference): Plan (the Automation panel, plan file import and export)
/// and Run (the dry run of the plan and Apply of its chosen stages). Stages are edited in the panel; every command keeps the
/// refusals of the session's guarded automation path.
/// </summary>
public sealed partial class StudioWindow
{
    private TabItem AutomationRibbonTab() => RibbonTab( StudioRibbonTab.Automation,
        UiText.RibbonAutomation,
        Group( UiText.RibbonAutomationPlan,
            0,
            RibbonLarge( "panel-automation", UiText.AutomationPanel, "panels" ),
            Column( RibbonSmall( AutomationImportCommand, UiText.AutomationImport, "download" ), RibbonSmall( AutomationExportCommand, UiText.AutomationExport, "upload" ) ) ),
        Group( UiText.RibbonAutomationRun,
            0,
            PrimaryDryRun(),
            Column( RibbonSmall( AutomationApplyCommand, UiText.AutomationApply, "apply-next" ) ) ) );

    /// <summary>The dry run is the workspace's primary action: nothing is applied before it.</summary>
    private Button PrimaryDryRun()
    {
        var dryRun = RibbonLarge( AutomationDryRunCommand, UiText.AutomationDryRun, "skip" );
        dryRun.Classes.Add( StudioClasses.Primary );
        return dryRun;
    }
}
