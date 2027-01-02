using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.Ribbon;
using Vipl.BookProof.Workspaces.TestFixtures;
using Xunit;

namespace Vipl.BookProof.Workspaces.Edit.Tests;

// #709 moves formatting to a dedicated page. #647, #430 and #470 preserve the default editing ribbon and legacy editing layout.
public sealed class EditTests() : WorkspaceTests( new EditWorkspaceModule(),
    new( WorkspaceKind.Edit,
        WorkMode.Edit,
        StudioRibbonTab.Format,
        [ StudioRibbonTab.Home, StudioRibbonTab.Format, StudioRibbonTab.Insert, StudioRibbonTab.Styles, StudioRibbonTab.Design, StudioRibbonTab.References, StudioRibbonTab.Epub, StudioRibbonTab.Proofing, StudioRibbonTab.View ],
        [] ) )
{
    // #647. Both authoring galleries work even without the Styles workspace.
    [ Fact ]
    public void SuppliesFiveAuthoringPages()
    {
        var ribbons = Pages( key => "en-" + key );
        Assert.Equal( [ ( 10, StudioRibbonTab.Home ), ( 15, StudioRibbonTab.Format ), ( 20, StudioRibbonTab.Styles ), ( 30, StudioRibbonTab.Design ), ( 40, StudioRibbonTab.Insert ) ],
            ribbons.Select( ribbon => ( ribbon.Page.Order, ribbon.Page.Tab ) ) );
        Assert.Equal( [ "en-Home", "en-RibbonFormat", "en-Styles", "en-Design", "en-Insert" ], ribbons.Select( ribbon => ribbon.Page.Title() ) );
    }

    // #239, #647 and #709. V18 puts Library before Optimization without changing narrow-width priorities.
    [ Fact ]
    public void AuthoringGroupsRetainPlacementAndRefreshCaptions()
    {
        var ribbons = TranslatedPages();
        Groups( ribbons[ 0 ], [ "clipboard", "book", "workspace", "output", "assistant", "help" ], [ 2, 0, 1, 3, 5, 4 ] );
        Groups( ribbons[ 1 ], [ "font", "paragraph", "active-style", "structure", "typography" ], [ 0, 0, 0, 2, 4 ] );
        Groups( ribbons[ 2 ], [ "gallery", "definitions", "library", "optimization" ], [ 0, 1, 4, 0 ] );
        Groups( ribbons[ 3 ], [ "themes", "colors", "original", "definitions", "library" ], [ 0, 0, 2, 1, 3 ] );
        Groups( ribbons[ 4 ], [ "content", "structure", "links" ], [ 1, 1, 2 ] );
    }

    // #709. The V18 Home page also offers the saved searches, the workspace chooser and the assistant's three commands.
    [ Fact ]
    public void HomeReachesSearchesWorkspacesAndTheAssistant()
    {
        var sections = TranslatedPages()[ 0 ].Sections;
        Assert.True( sections[ 1 ].Create().Items is [ RibbonButton { Id: "open-revision" }, RibbonColumn, RibbonButton { Id: "find-kept", Label: "sr-FindSavedSearches" } ] );
        Assert.True( sections[ 2 ].Create().Items is [ RibbonColumn, RibbonColumn, RibbonButton { Id: "workspace-choose", Label: "sr-Workspaces" } ] );
        Assert.True( sections[ 4 ].Create() is
        {
            Caption: "sr-Assistant", Items: [ RibbonButton { Id: "assistant-connect" },
            RibbonColumn { Items: [ RibbonButton { Id: "assistant-permissions" }, RibbonButton { Id: "assistant-activity" } ] } ]
        } );
    }

    // #709. Preview and Apply share the theme picker. Restore remains a distinct action.
    [ Fact ]
    public void DesignActionsStayWithTheirTargets()
    {
        var sections = TranslatedPages()[ 3 ].Sections;
        Assert.True( sections[ 0 ].Create().Items is [
            RibbonControl<EditRibbonField> { Placement: EditRibbonField.Design },
            RibbonColumn { Items: [ RibbonButton { Id: "preview-book-design" }, RibbonButton { Id: "apply-book-design" } ] } ] );
        Assert.True( sections[ 2 ].Create() is { Caption: "sr-RibbonRestoreDesign", Items: [ RibbonButton { Id: "restore-book-design" } ] } );
    }

    // #349, #355 and #647. Preserve the fields, gallery, toggles and icon-only menus.
    [ Fact ]
    public void FieldsTogglesAndMenusStayBoundToTheEditor()
    {
        var controls = Items();
        var buttons = controls.OfType<RibbonButton>().ToArray();
        var menus = controls.OfType<RibbonChoiceMenu>().ToArray();
        Assert.Equal( [ EditRibbonField.FontFamily, EditRibbonField.FontSize, EditRibbonField.TextColor, EditRibbonField.Highlight, EditRibbonField.LineSpacing, EditRibbonField.QuickStyles, EditRibbonField.Block, EditRibbonField.Styles, EditRibbonField.Design, EditRibbonField.BookColors ],
            controls.OfType<RibbonControl<EditRibbonField>>().Select( control => control.Placement ) );
        Assert.Equal( [ "small-caps", "list", "ordered-list" ], buttons.Where( button => button.Checkable ).Select( button => button.Id ) );
        Assert.All( buttons, button => Assert.StartsWith( "sr-", button.Label, StringComparison.Ordinal ) );
        // #709. One dialog edits both paragraph margins without an intermediate menu.
        Assert.True( Assert.Single( buttons, button => button.Id == "paragraph-properties" ) is { Label: "sr-RibbonParagraphSpacing", Size: RibbonCommandSize.Icon } );
        Assert.Equal( 6, menus.Length );
        Assert.All( menus, menu => Assert.False( menu.ShowLabel ) );
        var actions = Assert.Single( menus, menu => menu.Label == "sr-RibbonStyleActions" );
        Assert.Equal( [ "update-style-from-selection", "style-from-selection", "style-inventory" ], actions.Choices.Select( choice => choice.Id ) );
    }

    // #471, #647 and #355 (941f04da). #709 keeps one menu entry per paste action and preserves the PDF page option.
    // #746, "give each action one identity": the menu calls the action of its button what the button itself is called, so the separate words
    // "Paste special" and "Insert marker" for the same commands are gone. The caption beside the icon stays the short one.
    [ Fact ]
    public void SplitButtonsKeepPrimaryActionsAndOrderedChoices()
    {
        var split = Items().OfType<RibbonSplitButton>().ToArray();
        Assert.Equal( [ "paste", "insert-table", "insert-page" ], split.Select( button => button.Id ) );
        Assert.All( split, button => Assert.Equal( button.Name ?? button.Label, button.Choices[ 0 ].Label ) );
        Assert.True( split[ 0 ] is { Label: "sr-Paste", Choices: [ ( "sr-PasteWithOptions", "paste" ), ( "sr-RibbonPasteAsPlainText", "paste-plain" ) ] } );
        Assert.True( split[ 1 ].Choices is [ ( "sr-RibbonInsertTable", "insert-table" ), ( "sr-RibbonFromClipboard", "table-from-clipboard" ) ] );
        Assert.True( split[ 2 ].Choices is [ ( "sr-PageMarker", "insert-page" ), ( "sr-RibbonAutoIncrement", "page-auto-increment" ), ( "sr-RibbonUsePdfPage", "page-from-pdf" ) ] );
    }

    private WorkspaceRibbon[] Pages( Func<string, string> text )
    {
        using var host = Compose();
        return [ .. host.GetServices<WorkspaceRibbonFactory>().Select( create => create( text ) ).OrderBy( ribbon => ribbon.Page.Order ) ];
    }

    private WorkspaceRibbon[] TranslatedPages()
    {
        var language = "en-";
        var ribbons = Pages( key => language + key );
        Assert.Equal( "en-Home", ribbons[ 0 ].Page.Title() );
        language = "sr-";
        return ribbons;
    }

    private RibbonItem[] Items() => [ .. TranslatedPages().SelectMany( ribbon => ribbon.Sections ).SelectMany( section => Controls( section.Create().Items ) ) ];

    private static void Groups( WorkspaceRibbon ribbon, string[] names, int[] priorities )
    {
        Assert.StartsWith( "sr-", ribbon.Page.Title(), StringComparison.Ordinal );
        Assert.Equal( names, ribbon.Sections.Select( section => section.Id ) );
        Assert.Equal( priorities, ribbon.Sections.Select( section => section.Create().Priority ) );
        foreach ( var ( index, section ) in ribbon.Sections.Index() )
        {
            Assert.Equal( ribbon.Page.Tab, section.Tab );
            Assert.Equal( ( index + 1 ) * 10, section.Order );
            Assert.StartsWith( "sr-", section.Create().Caption, StringComparison.Ordinal );
        }
    }

    private static IEnumerable<RibbonItem> Controls( IEnumerable<RibbonItem> items ) => items.SelectMany( item => item switch
    {
        RibbonRow row => Controls( row.Items ),
        RibbonColumn column => Controls( column.Items ),
        _ => [ item ]
    } );
}
