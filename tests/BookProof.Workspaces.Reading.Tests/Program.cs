using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.Core;
using Vipl.BookProof.Modules;
using Vipl.BookProof.Ribbon;
using Vipl.BookProof.Workspaces.Reading;
using Vipl.BookProof.Workspaces.TestFixtures;

// #647, #430 and #470 preserve the Reading arrangement and annotation tools (#441).
var module = new ReadingWorkspaceModule();

var result = WorkspaceChecks.Run( module,
    new( WorkspaceKind.Reading,
        WorkMode.Edit,
        StudioRibbonTab.Reading,
        [ StudioRibbonTab.Reading, StudioRibbonTab.Annotations, StudioRibbonTab.View ],
        [],
        EditingArrangement.Reading ) );

if ( result != 0 )
    return result;

// #647 and #441. A single Reading package contributes both pages in the full host's order.
// GuiSuite.ReadingRibbons continues to exercise the real controls and their narrow layouts.
using var provider = ModuleComposition.Build( new ServiceCollection(), [ module ] );

var pages = provider.GetServices<WorkspaceRibbonFactory>().Select( create => create( key => key ) ).ToArray();

if ( pages is not [ { Page: { Tab: StudioRibbonTab.Reading, Order: 120 } } reading,
    { Page: { Tab: StudioRibbonTab.Annotations, Order: 130 } } marks ] ||
    reading.Page.Title() != "RibbonReading" || marks.Page.Title() != "RibbonAnnotations" ||
    !Ordered( reading, "navigation", "chapters", "typography", "flow", "source-pages", "dictionaries" ) ||
    !Ordered( marks, "text-marks", "draw", "colors", "margins", "review-marks" ) )
    return 1;

Console.WriteLine( "PASS Reading and Annotations keep their ordered groups" );

// #653 and #441. The optional dictionary commands come from the installed providers.
// Page markers remain a checkbox and the reading scale and leading stay in the same column.
if ( reading.Sections[ 5 ].Create() is not { CommandSurface: StudioCommandSurface.ReadingDictionaries, Items.IsEmpty: true, Priority: 3 } ||
    reading.Sections[ 4 ].Create().Items is not [ RibbonColumn { Items: [ RibbonCheckBox { Id: "toggle-page-markers" }, RibbonRow ] } ] ||
    reading.Sections[ 2 ].Create().Items is not [ RibbonColumn, RibbonColumn
    {
        Items: [ RibbonField { Kind: RibbonFieldKind.ReadingScale },
        RibbonField { Kind: RibbonFieldKind.ReadingLeading } ]
    }, RibbonColumn ] )
    return 1;

Console.WriteLine( "PASS Reading fields and the optional dictionary surface retain their positions" );

// #441. All ink tools are toggles and the two margin controls remain paired.
if ( marks.Sections[ 1 ].Create().Items is not [ RibbonColumn
    {
        Items: [
            RibbonRow { Items: [ RibbonButton { Id: "ink-pen", Checkable: true }, RibbonButton { Id: "ink-pencil", Checkable: true } ] },
            RibbonRow { Items: [ RibbonButton { Id: "ink-marker", Checkable: true }, RibbonButton { Id: "ink-eraser", Checkable: true } ] } ]
    } ] ||
    marks.Sections[ 3 ].Create().Items is not [ RibbonColumn
    {
        Items: [ RibbonField { Kind: RibbonFieldKind.AnnotationMarginSide },
        RibbonField { Kind: RibbonFieldKind.AnnotationMarginWidth } ]
    } ] )
    return 1;

Console.WriteLine( "PASS Annotation tools preserve the pen, pencil, marker, eraser and both margin fields" );

return 0;

static bool Ordered( WorkspaceRibbon ribbon, params string[] ids ) =>
    ribbon.Sections.All( section => section.Tab == ribbon.Page.Tab ) &&
    ribbon.Sections.OrderBy( section => section.Order ).Select( section => section.Id ).SequenceEqual( ids );
