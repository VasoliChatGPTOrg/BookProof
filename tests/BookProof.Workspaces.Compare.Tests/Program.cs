using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.Core;
using Vipl.BookProof.Modules;
using Vipl.BookProof.Ribbon;
using Vipl.BookProof.Workspaces.Compare;
using Vipl.BookProof.Workspaces.Compare.Tests;
using Vipl.BookProof.Workspaces.TestFixtures;

// #647, #430 and #470 preserve the comparison layout and its optional validation and editing tabs.
var module = new CompareWorkspaceModule();

var result = WorkspaceChecks.Run( module,
    new( WorkspaceKind.Compare,
        WorkMode.Compare,
        StudioRibbonTab.Compare,
        [ StudioRibbonTab.Home, StudioRibbonTab.Proofing, StudioRibbonTab.Compare, StudioRibbonTab.View ],
        [ StudioRibbonTab.Styles, StudioRibbonTab.Design, StudioRibbonTab.Insert, StudioRibbonTab.References, StudioRibbonTab.Epub, StudioRibbonTab.Validation ] ) );

if ( result != 0 )
    return result;

// #647 and #239 (8891740c). Preserve header placement, group order and the distinct narrow-screen priorities.
await using var services = ModuleComposition.Build( new ServiceCollection(), [ module ] );

var language = "en-";

var ribbon = services.GetRequiredService<WorkspaceRibbonFactory>()( key => language + key );

if ( ribbon.Page is not { Tab: StudioRibbonTab.Compare, Order: 100 } || ribbon.Page.Title() != "en-Compare" ||
    ribbon.Sections.Any( section => section.Tab != ribbon.Page.Tab ) ||
    !ribbon.Sections.Select( section => ( section.Id, section.Order ) ).SequenceEqual(
        [ ( "sources", 10 ), ( "comparison", 20 ), ( "typography", 30 ), ( "changes", 40 ), ( "review", 50 ), ( "batch", 60 ) ] ) )
    return 1;

language = "sr-";

var groups = ribbon.Sections.Select( section => section.Create() ).ToArray();

if ( ribbon.Page.Title() != "sr-Compare" || !groups.Select( group => group.Priority ).SequenceEqual( [ 0, 0, 1, 0, 0, 3 ] ) ||
    !groups.Select( group => group.Caption ).SequenceEqual( [ "sr-Sources", "sr-Comparison", "sr-UniformTypographyGroup", "sr-Changes", "sr-Review", "sr-RibbonBatch" ] ) )
    return 1;

Console.WriteLine( "PASS Compare contributes six ordered groups with independent priorities and live captions" );

// #433, #471 and #647. Preserve the named, icon-only selector and its separate reference commands.
var items = groups.SelectMany( group => group.Items ).SelectMany( Leaves ).ToArray();

var menus = items.OfType<RibbonChoiceMenu>().ToArray();

if ( menus.Length != 8 || menus.Single( menu => !menu.ShowLabel ) is not
    { ControlName: "StudioReferenceSources", Label: "sr-VisibleReferenceSources", Choices: [ ( "sr-RibbonOriginalOcr", "reference-original" ), ( "sr-RibbonScannedPdf", "reference-pdf" ) ] } ||
    menus.Any( menu => menu.Choices.Any( choice => !choice.Label.StartsWith( language, StringComparison.Ordinal ) ) ) )
    return 1;

Console.WriteLine( "PASS The source selector keeps both reference commands and every menu resolves current labels" );

// #647 extends the #239 comparison controls. The host binds both live fields and owns toggle state.
var buttons = items.OfType<RibbonButton>().ToArray();

if ( !items.OfType<RibbonField>().Select( field => field.Kind ).SequenceEqual( [ RibbonFieldKind.ComparisonOptions, RibbonFieldKind.ChangePosition ] ) ||
    !buttons.Where( button => button.Checkable ).Select( button => button.Id ).SequenceEqual( [ "swap-text-panes", "uniform-typography" ] ) ||
    buttons.Single( button => button.Size == RibbonCommandSize.Large ).Id != "accept" )
    return 1;

Console.WriteLine( "PASS Compare retains its live options and position, both command toggles and the large confirm action" );

return await ReferenceSourceChecks.RunAsync();

static IEnumerable<RibbonItem> Leaves( RibbonItem item ) => item switch
{
    RibbonColumn column => column.Items.SelectMany( Leaves ),
    RibbonRow row => row.Items.SelectMany( Leaves ),
    _ => [ item ]
};
