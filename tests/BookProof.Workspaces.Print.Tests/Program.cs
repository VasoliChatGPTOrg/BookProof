using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.Core;
using Vipl.BookProof.Modules;
using Vipl.BookProof.PrintModel;
using Vipl.BookProof.Ribbon;
using Vipl.BookProof.Workspaces.Print;
using Vipl.BookProof.Workspaces.TestFixtures;

// #647, #430 and #470 preserve the V17 page, typesetting and output tabs plus optional Validation (#442).
var module = new PrintWorkspaceModule();

var result = WorkspaceChecks.Run( module,
    new( WorkspaceKind.Print,
        WorkMode.Edit,
        StudioRibbonTab.PageLayout,
        [ StudioRibbonTab.PageLayout, StudioRibbonTab.Typesetting, StudioRibbonTab.Preparation, StudioRibbonTab.BookMatter, StudioRibbonTab.PrintOutput, StudioRibbonTab.View ],
        [ StudioRibbonTab.Validation ] ) );

if ( result != 0 )
    return result;

// #647 and #442. Extend the layout checks from 44dd63a6 to the five pages delivered
// without a StudioWindow. The inspector must follow the same setting group as the ribbon.
using var provider = ModuleComposition.Build( new ServiceCollection(), [ module ] );

var language = "en-";

var pages = provider.GetServices<WorkspaceRibbonFactory>()
    .Select( create => create( key => language + key ) )
    .OrderBy( page => page.Page.Order )
    .ThenBy( page => page.Page.Tab )
    .ToArray();

var tabs = provider.GetRequiredService<WorkspaceDescriptor>().Tabs;

if ( pages.Length != 5 || !pages.Select( page => page.Page.Tab ).Append( StudioRibbonTab.View ).SequenceEqual( tabs ) ||
    pages.Any( page => page.Page.Order != 80 || page.Page.Title() != "en-PrintTab" + page.Page.Tab ) )
    return 1;

Console.WriteLine( "PASS Print contributes the five ordered pages between Proofing and Validation" );

// #442 and #647. Preserve every placement from 5d4d26fc, including repeated commands,
// narrow-window priority, row boundaries and the fields that edit the current profile.
language = "sr-";

foreach ( var ( index, page ) in pages.Index() )
{
    var layout = PrintRibbons.Layouts[ index ];
    if ( page.Page is not RibbonPage<PrintRibbonLayout> header || header.Model != layout ||
        header.Title() != "sr-PrintTab" + header.Tab || page.Sections.Length != layout.Sections.Length )
        return 1;

    foreach ( var ( position, section ) in page.Sections.Index() )
    {
        var expected = layout.Sections[ position ];
        var group = section.Create();
        if ( section.Tab != header.Tab || section.Id != expected.Section.ToString() || section.Order != ( position + 1 ) * 10 ||
            group.Caption != "sr-PrintGroup" + expected.Section || group.Priority != expected.Priority ||
            !Matches( group.Items.SkipLast( 1 ), expected.Large ) || group.Items.LastOrDefault() is not RibbonColumn column ||
            column.Items.Length != expected.Rows.Length )
            return 1;
        foreach ( var ( row, item ) in column.Items.Index() )
        {
            if ( item is not RibbonRow controls || !Matches( controls.Items, expected.Rows[ row ] ) )
                return 1;
        }
    }
}

Console.WriteLine( "PASS Print keeps the inspector model, translated captions, priorities and complete command grid" );

// #647. Excluding this workspace also removes its five page factories.
using var reduced = ModuleComposition.Build( new ServiceCollection(), [ module ], disabled: new HashSet<ModuleId> { module.Descriptor.Id } );

if ( reduced.GetServices<WorkspaceRibbonFactory>().Any() )
    return 1;

Console.WriteLine( "PASS Omitting the Print workspace removes every Print ribbon registration" );

return 0;

static bool Matches( IEnumerable<RibbonItem> controls, IEnumerable<PrintRibbonPlacement> placements ) =>
    controls.Cast<RibbonControl<PrintRibbonPlacement>>().Select( control => control.Placement ).SequenceEqual( placements );
