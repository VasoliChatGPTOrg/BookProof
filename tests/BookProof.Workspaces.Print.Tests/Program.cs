using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.Modules;
using Vipl.BookProof.PrintModel;
using Vipl.BookProof.Ribbon;
using Vipl.BookProof.Workspaces.TestFixtures;
using Xunit;

namespace Vipl.BookProof.Workspaces.Print.Tests;

// #647, #430 and #470 preserve the V17 print pages plus optional Validation (#442).
public sealed class PrintTests() : WorkspaceTests( new PrintWorkspaceModule(),
    new( WorkspaceKind.Print,
        WorkMode.Edit,
        StudioRibbonTab.PageLayout,
        [ StudioRibbonTab.Home, StudioRibbonTab.PageLayout, StudioRibbonTab.Typesetting, StudioRibbonTab.Preparation, StudioRibbonTab.BookMatter, StudioRibbonTab.PrintOutput, StudioRibbonTab.View ],
        [ StudioRibbonTab.Validation ] ) )
{
    // #647 and #442. Extend 44dd63a6 to the five pages delivered without a StudioWindow.
    [ Fact ]
    public void FiveOrderedPagesPrecedeView()
    {
        using var provider = Compose();
        var pages = Pages( provider, key => "en-" + key );
        Assert.Equal( 5, pages.Length );
        Assert.Equal( provider.GetRequiredService<WorkspaceDescriptor>().Tabs, pages.Select( page => page.Page.Tab ).Prepend( StudioRibbonTab.Home ).Append( StudioRibbonTab.View ) );
        Assert.All( pages, page =>
        {
            Assert.Equal( 80, page.Page.Order );
            Assert.Equal( "en-PrintTab" + page.Page.Tab, page.Page.Title() );
        } );
    }

    // #442 and #647. Preserve every placement from 5d4d26fc, including repeats, row boundaries and narrow priorities.
    [ Fact ]
    public void LiveCaptionsAndCommandsMatchTheInspectorModel()
    {
        using var provider = Compose();
        var language = "en-";
        var pages = Pages( provider, key => language + key );
        language = "sr-";
        foreach ( var ( index, page ) in pages.Index() )
        {
            var layout = PrintRibbons.Layouts[ index ];
            var header = Assert.IsType<RibbonPage<PrintRibbonLayout>>( page.Page );
            Assert.Equal( layout, header.Model );
            Assert.Equal( "sr-PrintTab" + header.Tab, header.Title() );
            Assert.Equal( layout.Sections.Length, page.Sections.Length );
            foreach ( var ( position, section ) in page.Sections.Index() )
            {
                var expected = layout.Sections[ position ];
                var group = section.Create();
                Assert.Equal( header.Tab, section.Tab );
                Assert.Equal( expected.Section.ToString(), section.Id );
                Assert.Equal( ( position + 1 ) * 10, section.Order );
                Assert.Equal( "sr-PrintGroup" + expected.Section, group.Caption );
                Assert.Equal( expected.Priority, group.Priority );
                Match( group.Items.SkipLast( 1 ), expected.Large );
                var column = Assert.IsType<RibbonColumn>( group.Items.Last() );
                Assert.Equal( expected.Rows.Length, column.Items.Length );
                foreach ( var ( row, item ) in column.Items.Index() )
                {
                    Match( Assert.IsType<RibbonRow>( item ).Items, expected.Rows[ row ] );
                }
            }
        }
    }

    // #647. Excluding Print removes its five page factories.
    [ Fact ]
    public void DisabledWorkspaceRemovesEveryPrintPage()
    {
        var module = new PrintWorkspaceModule();
        using var reduced = ModuleComposition.Build( new ServiceCollection(), [ module ], disabled: new HashSet<ModuleId> { module.Descriptor.Id } );
        Assert.Empty( reduced.GetServices<WorkspaceRibbonFactory>() );
    }

    private static WorkspaceRibbon[] Pages( IServiceProvider provider, Func<string, string> text ) =>
        [ .. provider.GetServices<WorkspaceRibbonFactory>().Select( create => create( text ) ).OrderBy( page => page.Page.Order ).ThenBy( page => page.Page.Tab ) ];

    private static void Match( IEnumerable<RibbonItem> controls, IEnumerable<PrintRibbonPlacement> placements ) =>
        Assert.Equal( placements, controls.Cast<RibbonControl<PrintRibbonPlacement>>().Select( control => control.Placement ) );
}
