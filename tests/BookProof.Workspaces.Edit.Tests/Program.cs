using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.Core;
using Vipl.BookProof.Modules;
using Vipl.BookProof.Ribbon;
using Vipl.BookProof.Workspaces.Edit;
using Vipl.BookProof.Workspaces.TestFixtures;

// #647, #430 and #470 preserve the default editing ribbon and the legacy editing layout.
var module = new EditWorkspaceModule();

var result = WorkspaceChecks.Run( module,
    new( WorkspaceKind.Edit,
        WorkMode.Edit,
        StudioRibbonTab.Home,
        [ StudioRibbonTab.Home, StudioRibbonTab.Styles, StudioRibbonTab.Design, StudioRibbonTab.Insert, StudioRibbonTab.References, StudioRibbonTab.Epub, StudioRibbonTab.Proofing, StudioRibbonTab.View ],
        [] ) );

if ( result != 0 )
    return result;

// #647 and #355 (d61c4aa8, 941f04da). Home and Insert stay in the original header order
// with the two authoring galleries even in a composition without the Styles workspace.
await using var host = ModuleComposition.Build( new ServiceCollection(), [ module ] );

var language = "en-";

var ribbons = host.GetServices<WorkspaceRibbonFactory>().Select( create => create( key => language + key ) ).OrderBy( ribbon => ribbon.Page.Order ).ToArray();

if ( !ribbons.Select( ribbon => ( ribbon.Page.Order, ribbon.Page.Tab ) ).SequenceEqual(
    [ ( 10, StudioRibbonTab.Home ), ( 20, StudioRibbonTab.Styles ), ( 30, StudioRibbonTab.Design ), ( 40, StudioRibbonTab.Insert ) ] ) ||
    !ribbons.Select( ribbon => ribbon.Page.Title() ).SequenceEqual( [ "en-Home", "en-Styles", "en-Design", "en-Insert" ] ) )
    return 1;

Console.WriteLine( "PASS Edit supplies all four authoring pages without a window or another workspace" );

// #239 and #647 (8891740c). Narrow-width priorities do not determine placement.
// Existing pages must pick up the host's next language without retaining old captions.
language = "sr-";

if ( !Groups( ribbons[ 0 ], [ "clipboard", "font", "paragraph", "structure", "active-style", "typography" ], [ 2, 0, 0, 2, 0, 4 ] ) ||
    !Groups( ribbons[ 1 ], [ "gallery", "definitions", "optimization", "library" ], [ 0, 1, 0, 4 ] ) ||
    !Groups( ribbons[ 2 ], [ "themes", "colors", "apply", "original", "definitions", "library" ], [ 0, 0, 0, 2, 1, 3 ] ) ||
    !Groups( ribbons[ 3 ], [ "content", "structure", "links" ], [ 1, 1, 2 ] ) )
    return 1;

Console.WriteLine( "PASS Edit separates placement from width priorities and refreshes all nineteen group captions" );

// #349, #355 and #647. All live fields bind to the editor. The new placement must not drop a
// checkable command, add a second gallery or turn an icon-only menu into a text button.
var controls = ribbons.SelectMany( ribbon => ribbon.Sections ).SelectMany( section => Controls( section.Create().Items ) ).ToArray();

var buttons = controls.OfType<RibbonButton>().ToArray();

var menus = controls.OfType<RibbonChoiceMenu>().ToArray();

if ( !controls.OfType<RibbonControl<EditRibbonField>>().Select( control => control.Placement ).SequenceEqual( Enum.GetValues<EditRibbonField>() ) ||
    !buttons.Where( button => button.Checkable ).Select( button => button.Id ).SequenceEqual( [ "small-caps", "list", "ordered-list" ] ) ||
    buttons.Any( button => !button.Label.StartsWith( "sr-", StringComparison.Ordinal ) ) ||
    menus.Length != 7 || menus.Any( menu => menu.ShowLabel ) ||
    !menus.Single( menu => menu.Label == "sr-RibbonStyleActions" ).Choices.Select( choice => choice.Id ).SequenceEqual(
        [ "update-style-from-selection", "style-from-selection", "style-inventory" ] ) )
    return 1;

Console.WriteLine( "PASS Edit preserves the live fields, toggles and icon menus of all four tabs" );

// #471, #647 and #355 (941f04da). Main button dispatch is independent of secondary choices,
// including Paste Special sharing the main paste command and the PDF page option.
var split = controls.OfType<RibbonSplitButton>().ToArray();

if ( !split.Select( button => button.Id ).SequenceEqual( [ "paste", "insert-table", "insert-page" ] ) ||
    split[ 0 ].Choices is not [ ( "sr-Paste", "paste" ), ( "sr-RibbonPasteAsPlainText", "paste-plain" ), ( "sr-RibbonPasteSpecial", "paste" ) ] ||
    split[ 1 ].Choices is not [ ( "sr-RibbonInsertTable", "insert-table" ), ( "sr-RibbonFromClipboard", "table-from-clipboard" ) ] ||
    split[ 2 ].Choices is not [ ( "sr-RibbonInsertMarker", "insert-page" ), ( "sr-RibbonAutoIncrement", "page-auto-increment" ), ( "sr-RibbonUsePdfPage", "page-from-pdf" ) ] )
    return 1;

Console.WriteLine( "PASS Edit retains the primary actions and ordered choices of all split buttons" );

return 0;

static bool Groups( WorkspaceRibbon ribbon, string[] names, int[] priorities ) =>
    ribbon.Page.Title().StartsWith( "sr-", StringComparison.Ordinal ) &&
    ribbon.Sections.Select( section => section.Id ).SequenceEqual( names ) &&
    ribbon.Sections.Select( section => section.Create().Priority ).SequenceEqual( priorities ) &&
    ribbon.Sections.Select( ( section, index ) => section.Tab == ribbon.Page.Tab && section.Order == ( index + 1 ) * 10 &&
        section.Create().Caption.StartsWith( "sr-", StringComparison.Ordinal ) ).All( matched => matched );

static IEnumerable<RibbonItem> Controls( IEnumerable<RibbonItem> items ) => items.SelectMany( item => item switch
{
    RibbonRow row => Controls( row.Items ),
    RibbonColumn column => Controls( column.Items ),
    _ => [ item ]
} );
