using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Vipl.BookProof.Shell.Panels;
using Xunit;

namespace Vipl.BookProof.Shell.Tests;

public sealed partial class ShellSuite
{
    // #651. The preferred tab and the first workspace tab can both be absent in a smaller edition.
    [ AvaloniaFact ]
    public void SelectsAvailableRibbonTab()
    {
        TabItem compare = new()
        {
            Tag = StudioRibbonTab.Compare
        };
        TabItem view = new()
        {
            Tag = StudioRibbonTab.View
        };
        TabControl tabs = new()
        {
            Items = { compare, view }
        };
        Grid shell = new();
        RibbonInteraction input = new( shell, shell, tabs, () => new WorkspaceState(), () => [] );
        input.Select( StudioRibbonTab.Home, StudioRibbonTab.Compare, tab => tab != compare );
        Assert.Same( view, tabs.SelectedItem );
        input.Select( StudioRibbonTab.Review, StudioRibbonTab.View, _ => true );
        Assert.Same( compare, tabs.SelectedItem );
    }

    // #651. A temporary peek never changes the saved collapsed state or leaks into a replacement session.
    [ AvaloniaFact ]
    public void PeeksOnlyWhileCollapsed()
    {
        WorkspaceState state = new()
        {
            RibbonCollapsed = true
        };
        TabControl tabs = new();
        Grid shell = new();
        RibbonInteraction input = new( shell, shell, tabs, () => state, () => [] );
        input.PeekRibbon( true );
        Assert.Equal( 2, Grid.GetRowSpan( tabs ) );
        Assert.True( state.RibbonCollapsed );
        state = new WorkspaceState
        {
            RibbonCollapsed = false
        };
        input.PeekRibbon( true );
        Assert.Equal( 1, Grid.GetRowSpan( tabs ) );
    }
}
