using Vipl.BookProof.Ribbon;

namespace Vipl.BookProof.Workspaces.Automation;

/// <summary>Keep the plan editor, guarded execution and edit history distinct (#598, #709).</summary>
internal static class AutomationRibbon
{
    internal static WorkspaceRibbon Create( Func<string, string> text )
    {
        const StudioRibbonTab tab = StudioRibbonTab.Automation;
        var tools = new RibbonTools( text );
        return new( new( tab, 150, () => text( "RibbonAutomation" ) ),
            new RibbonSection( tab, "plan", 10, Plan ),
            new RibbonSection( tab, "run", 20, Run ),
            new RibbonSection( tab, "history", 30, History ) );

        RibbonGroupContent Plan() => tools.Group( "RibbonAutomationPlan",
            0,
            new RibbonSplitButton( "automation-add-text",
                text( "AutomationNewStage" ),
                "plus",
                ( text( "AutomationAddTextStage" ), "automation-add-text" ),
                ( text( "AutomationAddCssStage" ), "automation-add-css" ),
                ( text( "AutomationAddHtmlStage" ), "automation-add-html" ),
                ( text( "AutomationAddMoveStage" ), "automation-add-move" ) ),
            new RibbonColumn(
                new RibbonRow( tools.Icon( "automation-edit", "AutomationEditStage", "edit" ),
                    tools.Icon( "automation-move-up", "TransformRuleMoveUp", "chevron-up" ), tools.Icon( "automation-move-down", "TransformRuleMoveDown", "chevron-down" ) ),
                new RibbonRow( tools.Icon( "automation-toggle", "AutomationToggleStage", "eye" ), tools.Icon( "automation-remove", "AutomationRemoveStage", "trash" ) ) ),
            tools.Large( "panel-automation", "AutomationPanel", "panels" ),
            tools.Pair( ( "automation-import", "AutomationImport", "download" ), ( "automation-export", "AutomationExport", "upload" ) ) );

        RibbonGroupContent Run() => tools.Group( "RibbonAutomationRun",
            0,
            new RibbonButton( "automation-dry-run", text( "AutomationDryRun" ), "skip", RibbonCommandSize.Large, Primary: true ),
            tools.Large( "automation-apply", "AutomationApply", "apply-next" ),
            tools.Icon( "automation-cancel", "AutomationCancelRun", "close" ) );

        RibbonGroupContent History() => tools.Group( "History", 0,
            tools.Pair( ( "history", "History", "history" ), ( "automation-report", "AutomationReport", "export-epub" ) ) );
    }
}
