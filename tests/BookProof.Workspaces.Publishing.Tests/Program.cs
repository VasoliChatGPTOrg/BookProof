using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.Core;
using Vipl.BookProof.Modules;
using Vipl.BookProof.Ribbon;
using Vipl.BookProof.Workspaces.Publishing;
using Vipl.BookProof.Workspaces.TestFixtures;

// #647, #430 and #470 preserve the publishing entry tab and shared validation (#600).
var module = new PublishingWorkspaceModule();

var result = WorkspaceChecks.Run( module,
    new( WorkspaceKind.Publishing,
        WorkMode.Edit,
        StudioRibbonTab.Publishing,
        [ StudioRibbonTab.Publishing, StudioRibbonTab.Epub, StudioRibbonTab.Validation, StudioRibbonTab.View ],
        [ StudioRibbonTab.Proofing ] ) );

if ( result != 0 )
    return result;

// #647 and #600. Extend 44dd63a6 with the V17 order, labels and primary action of the
// Publishing ribbon from 9a429d0c. The original Studio test still drives the real handlers.
using var enabled = ModuleComposition.Build( new ServiceCollection(), [ module ] );

var create = enabled.GetServices<WorkspaceRibbonFactory>().Single();

var prefix = "en-";

var page = create( key => prefix + key );

const StudioRibbonTab publishing = StudioRibbonTab.Publishing;

if ( page.Page.Tab != publishing || page.Page.Order != 140 || page.Page.Title() != "en-RibbonPublishing" ||
    page.Sections.Any( section => section.Tab != publishing ) ||
    !page.Sections.Select( section => ( section.Id, section.Order ) ).SequenceEqual( [ ( "publication", 10 ), ( "preflight", 20 ), ( "export", 30 ) ] ) )
    return 1;

Console.WriteLine( "PASS Publishing contributes its page and three groups in the original order" );

prefix = "sr-";

var groups = page.Sections.Select( section => section.Create() ).ToArray();

var buttons = groups.SelectMany( group => group.Items ).SelectMany( Buttons ).ToArray();

string[] commands = [ "metadata", "book-cover", "manage-languages", "panel-publication", "validation-epubcheck",
    "optimize-styles", "accessibility-audit", "export", "workspace-print", "publication-readiness" ];

if ( page.Page.Title() != "sr-RibbonPublishing" || !groups.Select( group => group.Caption ).SequenceEqual( [ "sr-RibbonPublication", "sr-RibbonPreflight", "sr-RibbonExportGroup" ] ) ||
    !groups.Select( group => group.Priority ).SequenceEqual( [ 0, 1, 0 ] ) || !buttons.Select( button => button.Id ).SequenceEqual( commands ) ||
    buttons.Any( button => !button.Label.StartsWith( prefix, StringComparison.Ordinal ) ) ||
    buttons.Single( button => button.Primary ) is not { Id: "export", Size: RibbonCommandSize.Large, Label: "sr-ExportEPUB" } )
    return 1;

Console.WriteLine( "PASS Publishing keeps ten stable commands and localizes the page, groups and buttons at creation" );

// #647. A reduced edition keeps independently registered pages.
var services = new ServiceCollection();

services.AddSingleton<WorkspaceRibbonFactory>( text => new( new( StudioRibbonTab.Automation, 150, () => text( "RibbonAutomation" ) ) ) );

using var reduced = ModuleComposition.Build( services, [ module ], disabled: new HashSet<ModuleId> { module.Descriptor.Id } );

if ( reduced.GetServices<WorkspaceRibbonFactory>().Single()( key => key ).Page.Tab != StudioRibbonTab.Automation )
    return 1;

Console.WriteLine( "PASS Omitting Publishing keeps the other workspace's ribbon contribution" );

return 0;

static IEnumerable<RibbonButton> Buttons( RibbonItem item ) => item switch
{
    RibbonButton button => [ button ],
    RibbonColumn column => column.Items.SelectMany( Buttons ),
    RibbonRow row => row.Items.SelectMany( Buttons ),
    _ => throw new ArgumentOutOfRangeException( nameof( item ) )
};
