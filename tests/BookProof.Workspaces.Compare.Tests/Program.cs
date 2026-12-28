using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.Ribbon;
using Vipl.BookProof.Workspaces.TestFixtures;
using Xunit;

namespace Vipl.BookProof.Workspaces.Compare.Tests;

// #709 changes the live tab order only. #647, #430 and #470 preserve the comparison layout and its optional validation and editing tabs.
public sealed class CompareTests() : WorkspaceTests( new CompareWorkspaceModule(),
    new( WorkspaceKind.Compare,
        WorkMode.Compare,
        StudioRibbonTab.Compare,
        [ StudioRibbonTab.Home, StudioRibbonTab.Compare, StudioRibbonTab.Proofing, StudioRibbonTab.Format, StudioRibbonTab.View ],
        [ StudioRibbonTab.Styles, StudioRibbonTab.Design, StudioRibbonTab.Insert, StudioRibbonTab.References, StudioRibbonTab.Epub, StudioRibbonTab.Validation ] ) )
{
    // #647 and #239 (8891740c). Preserve header placement, group order and the distinct narrow-screen priorities.
    [ Fact ]
    public void SixOrderedGroupsHaveIndependentPrioritiesAndLiveCaptions()
    {
        var ribbon = TranslatedRibbon();
        Assert.True( ribbon.Page is { Tab: StudioRibbonTab.Compare, Order: 100 } );
        Assert.All( ribbon.Sections, section => Assert.Equal( ribbon.Page.Tab, section.Tab ) );
        Assert.Equal( [ ( "sources", 10 ), ( "comparison", 20 ), ( "typography", 30 ), ( "changes", 40 ), ( "review", 50 ), ( "batch", 60 ) ],
            ribbon.Sections.Select( section => ( section.Id, section.Order ) ) );
        var groups = ribbon.Sections.Select( section => section.Create() ).ToArray();
        Assert.Equal( "sr-Compare", ribbon.Page.Title() );
        Assert.Equal( [ 0, 0, 1, 0, 0, 3 ], groups.Select( group => group.Priority ) );
        Assert.Equal( [ "sr-Sources", "sr-Comparison", "sr-UniformTypographyGroup", "sr-Changes", "sr-Review", "sr-RibbonBatch" ],
            groups.Select( group => group.Caption ) );
    }

    // #433, #471 and #647. Preserve the named, icon-only selector and its separate reference commands.
    [ Fact ]
    public void SourceSelectorAndMenusUseCurrentLabels()
    {
        var menus = Items().OfType<RibbonChoiceMenu>().ToArray();
        // #709. The live options field owns comparison settings. Only source, navigation and batch menus remain.
        Assert.Equal( 6, menus.Length );
        var selector = Assert.Single( menus, menu => !menu.ShowLabel );
        Assert.True( selector is
        {
            ControlName: "StudioReferenceSources", Label: "sr-VisibleReferenceSources",
            Choices: [ ( "sr-RibbonOriginalOcr", "reference-original" ), ( "sr-RibbonScannedPdf", "reference-pdf" ) ]
        } );
        Assert.All( menus.SelectMany( menu => menu.Choices ), choice => Assert.StartsWith( "sr-", choice.Label, StringComparison.Ordinal ) );
    }

    // #647 extends the #239 comparison controls. The host binds both live fields and owns toggle state.
    [ Fact ]
    public void ComparisonRetainsFieldsTogglesAndLargeConfirmAction()
    {
        var items = Items();
        var buttons = items.OfType<RibbonButton>().ToArray();
        Assert.Equal( [ RibbonFieldKind.ComparisonOptions, RibbonFieldKind.ChangePosition ], items.OfType<RibbonField>().Select( field => field.Kind ) );
        // #709. One report owns the aspect filter. A menu of identical commands cannot select an aspect.
        Assert.True( Assert.Single( buttons, button => button.Id == "change-types" ) is { Label: "sr-RibbonTypes", Size: RibbonCommandSize.Small } );
        var comparison = TranslatedRibbon().Sections.Single( section => section.Id == "comparison" ).Create();
        Assert.Contains( comparison.Items.SelectMany( Leaves ), item => item is RibbonButton { Id: "mode-edit" } );
        Assert.DoesNotContain( comparison.Items.SelectMany( Leaves ), item => item is RibbonChoiceMenu );
        Assert.Equal( [ "swap-text-panes", "uniform-typography" ], buttons.Where( button => button.Checkable ).Select( button => button.Id ) );
        Assert.Equal( "accept", Assert.Single( buttons, button => button.Size == RibbonCommandSize.Large ).Id );
    }

    private WorkspaceRibbon TranslatedRibbon()
    {
        using var services = Compose();
        var language = "en-";
        var ribbon = services.GetRequiredService<WorkspaceRibbonFactory>()( key => language + key );
        Assert.Equal( "en-Compare", ribbon.Page.Title() );
        language = "sr-";
        return ribbon;
    }

    private RibbonItem[] Items() => [ .. TranslatedRibbon().Sections.SelectMany( section => section.Create().Items ).SelectMany( Leaves ) ];

    private static IEnumerable<RibbonItem> Leaves( RibbonItem item ) => item switch
    {
        RibbonColumn column => column.Items.SelectMany( Leaves ),
        RibbonRow row => row.Items.SelectMany( Leaves ),
        _ => [ item ]
    };
}
