using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.Modules;
using Vipl.BookProof.Ribbon;
using Vipl.BookProof.Workspaces.TestFixtures;
using Xunit;

namespace Vipl.BookProof.Workspaces.Publishing.Tests;

// #647, #430 and #470 preserve the publishing entry tab and shared validation (#600). #420 opens the workspace with its publication pane.
public sealed class PublishingTests() : WorkspaceTests( new PublishingWorkspaceModule(),
    new( WorkspaceKind.Publishing, WorkMode.Edit, StudioRibbonTab.Publishing,
        [ StudioRibbonTab.Home, StudioRibbonTab.Publishing, StudioRibbonTab.Epub, StudioRibbonTab.Validation, StudioRibbonTab.View ],
        [ StudioRibbonTab.Proofing ] )
    {
        Panes = [ "publication" ]
    } )
{
    // #647 and #600. Extend 44dd63a6 with the V17 page and order from 9a429d0c.
    [ Fact ]
    public void PagePreservesTheThreeGroupsInOrder()
    {
        using var provider = Compose();
        var page = Assert.Single( provider.GetServices<WorkspaceRibbonFactory>() )( key => "en-" + key );
        Assert.Equal( StudioRibbonTab.Publishing, page.Page.Tab );
        Assert.Equal( 140, page.Page.Order );
        Assert.Equal( "en-RibbonPublishing", page.Page.Title() );
        Assert.All( page.Sections, section => Assert.Equal( StudioRibbonTab.Publishing, section.Tab ) );
        Assert.Equal( [ ( "publication", 10 ), ( "preflight", 20 ), ( "export", 30 ) ], page.Sections.Select( section => ( section.Id, section.Order ) ) );
    }

    // #600. The Studio test continues to drive the real handlers. #746 keeps Home apart from the task pages: the way to the Print workspace
    // is a command of Home, which every workspace shows, so this page no longer repeats it.
    [ Fact ]
    public void NineStableCommandsUseCurrentLabelsAndPrimaryExport()
    {
        using var provider = Compose();
        var prefix = "en-";
        var page = Assert.Single( provider.GetServices<WorkspaceRibbonFactory>() )( key => prefix + key );
        Assert.Equal( "en-RibbonPublishing", page.Page.Title() );
        prefix = "sr-";
        var groups = page.Sections.Select( section => section.Create() ).ToArray();
        var buttons = groups.SelectMany( group => group.Items ).SelectMany( Buttons ).ToArray();
        string[] commands = [ "metadata", "book-cover", "manage-languages", "panel-publication", "validation-epubcheck",
            "optimize-styles", "accessibility-audit", "export", "publication-readiness" ];
        Assert.Equal( "sr-RibbonPublishing", page.Page.Title() );
        Assert.Equal( [ "sr-RibbonPublication", "sr-RibbonPreflight", "sr-RibbonExportGroup" ], groups.Select( group => group.Caption ) );
        Assert.Equal( [ 0, 1, 0 ], groups.Select( group => group.Priority ) );
        Assert.Equal( commands, buttons.Select( button => button.Id ) );
        Assert.All( buttons, button => Assert.StartsWith( prefix, button.Label, StringComparison.Ordinal ) );
        Assert.True( Assert.Single( buttons, button => button.Primary ) is { Id: "export", Size: RibbonCommandSize.Large, Label: "sr-ExportEPUB" } );
    }

    // #647. A reduced edition keeps independently registered pages.
    [ Fact ]
    public void RemovingPublishingPreservesAutomation()
    {
        var services = new ServiceCollection();
        services.AddSingleton<WorkspaceRibbonFactory>( text => new( new( StudioRibbonTab.Automation, 150, () => text( "RibbonAutomation" ) ) ) );
        var module = new PublishingWorkspaceModule();
        using var reduced = ModuleComposition.Build( services, [ module ], disabled: new HashSet<ModuleId> { module.Descriptor.Id } );
        var factory = Assert.Single( reduced.GetServices<WorkspaceRibbonFactory>() );
        Assert.Equal( StudioRibbonTab.Automation, factory( key => key ).Page.Tab );
    }

    private static IEnumerable<RibbonButton> Buttons( RibbonItem item ) => item switch
    {
        RibbonButton button => [ button ],
        RibbonColumn column => column.Items.SelectMany( Buttons ),
        RibbonRow row => row.Items.SelectMany( Buttons ),
        _ => throw new ArgumentOutOfRangeException( nameof( item ) )
    };
}
