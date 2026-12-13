using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.Core;
using Vipl.BookProof.Modules;
using Vipl.BookProof.Ribbon;
using Vipl.BookProof.Workspaces.Automation;
using Vipl.BookProof.Workspaces.TestFixtures;

// #647, #430 and #470 preserve the automation entry tab, shared validation and optional EPUB tools (#598).
var module = new AutomationWorkspaceModule();

var result = WorkspaceChecks.Run( module,
    new( WorkspaceKind.Automation,
        WorkMode.Edit,
        StudioRibbonTab.Automation,
        [ StudioRibbonTab.Automation, StudioRibbonTab.Validation, StudioRibbonTab.View ],
        [ StudioRibbonTab.Epub ] ) );

if ( result != 0 )
    return result;

// #647 and #598. Keep the plan file commands separate from running a plan. The dry run is
// the primary command. GuiSuite.AutomationWorkspace still checks actual editing and Undo.
using var provider = ModuleComposition.Build( new ServiceCollection(), [ module ] );

var create = provider.GetRequiredService<WorkspaceRibbonFactory>();

var ribbon = create( key => key );

const StudioRibbonTab tab = StudioRibbonTab.Automation;

if ( ribbon.Page.Tab != tab || ribbon.Page.Order != 150 || ribbon.Page.Title() != "RibbonAutomation" ||
    ribbon.Sections is not [ { Tab: tab, Id: "plan", Order: 10 } plan, { Tab: tab, Id: "run", Order: 20 } run ] )
    return 1;

Console.WriteLine( "PASS The Automation page offers Plan before Run" );

if ( plan.Create() is not
    {
        Caption: "RibbonAutomationPlan", Priority: 0, Items: [
    RibbonButton { Id: "panel-automation", Size: RibbonCommandSize.Large },
    RibbonColumn { Items: [ RibbonButton { Id: "automation-import", Icon: "download" }, RibbonButton { Id: "automation-export", Icon: "upload" } ] } ]
    } )
    return 1;

Console.WriteLine( "PASS The plan column offers import and export beside the Automation panel" );

if ( run.Create() is not
    {
        Caption: "RibbonAutomationRun", Priority: 0, Items: [
    RibbonButton { Id: "automation-dry-run", Size: RibbonCommandSize.Large, Primary: true },
    RibbonColumn { Items: [ RibbonButton { Id: "automation-apply", Size: RibbonCommandSize.Small, Primary: false } ] } ]
    } )
    return 1;

Console.WriteLine( "PASS Dry run stays primary and Apply remains a separate action" );

return 0;
