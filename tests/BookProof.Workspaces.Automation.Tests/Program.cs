using System.Collections.Immutable;
using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.Ribbon;
using Vipl.BookProof.Workspaces.TestFixtures;
using Xunit;

namespace Vipl.BookProof.Workspaces.Automation.Tests;

// #647, #430 and #470 preserve the automation entry tab, shared validation and optional EPUB tools (#598).
// #421 ("batch operations", "Automation must preview changes") and the approved mock-up open it with the plan and its dry run.
public sealed class AutomationTests() : WorkspaceTests( new AutomationWorkspaceModule(),
    new( WorkspaceKind.Automation, WorkMode.Edit, StudioRibbonTab.Automation,
        [ StudioRibbonTab.Home, StudioRibbonTab.Automation, StudioRibbonTab.Validation, StudioRibbonTab.View ], [ StudioRibbonTab.Epub ] )
    {
        Panes = [ "automation" ]
    } )
{
    private ImmutableArray<RibbonItem> SectionItems( int index, string caption )
    {
        var group = CreateRibbon().Sections[ index ].Create();
        Assert.Equal( caption, group.Caption );
        Assert.Equal( 0, group.Priority );
        return group.Items;
    }

    // #647 and #598. GuiSuite.AutomationWorkspace still checks actual editing and Undo.
    [ Fact ]
    public void PlanPrecedesRunAndHistory()
    {
        var ribbon = CreateRibbon();
        const StudioRibbonTab tab = StudioRibbonTab.Automation;
        Assert.Equal( tab, ribbon.Page.Tab );
        Assert.Equal( 150, ribbon.Page.Order );
        Assert.Equal( "RibbonAutomation", ribbon.Page.Title() );
        Assert.True( ribbon.Sections is [ { Tab: tab, Id: "plan", Order: 10 }, { Tab: tab, Id: "run", Order: 20 }, { Tab: tab, Id: "history", Order: 30 } ] );
    }

    [ Fact ]
    public void PlanOffersImportAndExportBesideThePanel()
    {
        Assert.True( SectionItems( 0, "RibbonAutomationPlan" ) is [
                RibbonButton { Id: "panel-automation", Size: RibbonCommandSize.Large },
                RibbonColumn { Items: [ RibbonButton { Id: "automation-import", Icon: "download" }, RibbonButton { Id: "automation-export", Icon: "upload" } ] } ] );
    }

    // #709. Only the dry run is primary. History and the last run report have separate commands.
    [ Fact ]
    public void DryRunIsPrimaryAndApplyIsSeparate()
    {
        Assert.True( SectionItems( 1, "RibbonAutomationRun" ) is [
                RibbonButton { Id: "automation-dry-run", Size: RibbonCommandSize.Large, Primary: true },
                RibbonButton { Id: "automation-apply", Size: RibbonCommandSize.Large, Primary: false } ] );
        Assert.True( SectionItems( 2, "History" ) is [
                RibbonColumn { Items: [ RibbonButton { Id: "history" }, RibbonButton { Id: "automation-report", Primary: false } ] } ] );
    }

    private WorkspaceRibbon CreateRibbon()
    {
        using var provider = Compose();
        return provider.GetRequiredService<WorkspaceRibbonFactory>()( key => key );
    }
}
