using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.Modules;
using Xunit;

namespace Vipl.BookProof.Workspaces.TestFixtures;

/// <summary>The four package contracts from WorkspaceChecks (44dd63a6, #647, #667).</summary>
public abstract class WorkspaceTests( IBookProofModule module, WorkspaceDescriptor expected )
{
    // #647 and #709. Every workspace retains its persisted module ID across interface language changes.
    [ Fact ]
    public void KeepsSelectionId() => Assert.Equal( "workspace." + expected.Kind.ToString().ToLowerInvariant(), module.Descriptor.Id.Value );

    protected ServiceProvider Compose() => ModuleComposition.Build( new ServiceCollection(), [ module ] );

    // #647, #675. Concrete facts exercise restoration through each installed workspace's registered mode.
    protected void AssertSavedWorkspace()
    {
        using var host = Compose();
        var layout = host.GetRequiredService<WorkspaceDescriptor>();
        Assert.Equal( expected.Kind, WorkspaceCatalog.Active( layout.Kind, layout.Mode ) );
    }

    // #647 and #412. Check every field and the default selection against the original package fixture.
    [ Fact ]
    public void PreservesLayoutAndTabOrder()
    {
        using var enabled = Compose();
        var layout = Assert.Single( enabled.GetServices<WorkspaceDescriptor>() );
        Assert.Equal( expected.Kind, layout.Kind );
        Assert.Equal( expected.Arrangement, layout.Arrangement );
        Assert.Equal( expected.Mode, layout.Mode );
        Assert.Equal( expected.First, WorkspaceCatalog.Ribbon( layout, null ) );
        Assert.Equal( expected.First, layout.First );
        Assert.Equal<StudioRibbonTab>( expected.Tabs, layout.Tabs );
        Assert.Equal<StudioRibbonTab>( expected.Optional, layout.Optional );
        Assert.Equal<string>( expected.Panes, layout.Panes );
    }

    // #430 and #470. The validation tab is mandatory in some workspaces and optional in others.
    [ Fact ]
    public void SatisfiesSharedRibbonAndValidationRules()
    {
        using var enabled = Compose();
        var layout = enabled.GetRequiredService<WorkspaceDescriptor>();
        var kind = expected.Kind;
        var validates = kind is WorkspaceKind.Structure or WorkspaceKind.Review or WorkspaceKind.Publishing or WorkspaceKind.Accessibility or WorkspaceKind.Automation;
        var offersValidation = kind is WorkspaceKind.Print or WorkspaceKind.Compare;
        // #709. Home leads each built-in header while the task page remains selected.
        Assert.Equal( StudioRibbonTab.Home, layout.Tabs[ 0 ] );
        Assert.Contains( layout.First, layout.Tabs );
        Assert.Contains( StudioRibbonTab.View, layout.Tabs );
        Assert.Distinct( layout.Tabs.Concat( layout.Optional ) );
        Assert.Equal( WorkspaceCatalog.ModeFor( kind ), layout.Mode );
        Assert.Equal( layout.Mode == WorkMode.Compare, layout.Offers( StudioRibbonTab.Compare ) );
        Assert.Equal( validates, layout.Tabs.Contains( StudioRibbonTab.Validation ) );
        Assert.Equal( offersValidation, layout.Optional.Contains( StudioRibbonTab.Validation ) );
    }

    public static TheoryData<StudioRibbonTab> SavedTabs => [ .. Enum.GetValues<StudioRibbonTab>() ];

    // #647. Preserve every saved tab including aliases and the fallback for unavailable pages.
    [ Theory ]
    [ MemberData( nameof( SavedTabs ) ) ]
    public void RestoresOfferedTabOrFallsBackToInitialTab( StudioRibbonTab tab )
    {
        using var enabled = Compose();
        var layout = enabled.GetRequiredService<WorkspaceDescriptor>();
        var normalized = WorkspaceTabs.NormalizeRibbon( tab );
        Assert.Equal( expected.Offers( normalized ) ? normalized : expected.First, WorkspaceCatalog.Ribbon( layout, tab ) );
    }

    // #647. Disabling a package must not mutate the first host.
    [ Fact ]
    public void CanBeRemovedIndependently()
    {
        using var enabled = Compose();
        var layout = enabled.GetRequiredService<WorkspaceDescriptor>();
        using var disabled = ModuleComposition.Build( new ServiceCollection(), [ module ], disabled: new HashSet<ModuleId> { module.Descriptor.Id } );
        Assert.Empty( disabled.GetServices<WorkspaceDescriptor>() );
        Assert.Same( layout, enabled.GetRequiredService<WorkspaceDescriptor>() );
    }
}
