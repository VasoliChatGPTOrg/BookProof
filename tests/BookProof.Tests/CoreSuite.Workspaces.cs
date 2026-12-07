namespace Vipl.BookProof.Tests;

internal sealed partial class CoreSuite
{
    private async Task WorkspaceCatalogChecks()
    {
        await Test( "Every built-in workspace opens with a ribbon it shows and offers no ribbon twice",
            () =>
            {
                Check( WorkspaceCatalog.BuiltIn.Select( descriptor => descriptor.Kind ).SequenceEqual( Enum.GetValues<WorkspaceKind>() ), "A workspace has no definition" );
                foreach ( var descriptor in WorkspaceCatalog.BuiltIn )
                {
                    Check( descriptor.Tabs.Contains( descriptor.First ) && descriptor.Tabs.Contains( StudioRibbonTab.View ), descriptor.Kind + " does not show its first ribbon or View" );
                    Check( !descriptor.Tabs.Intersect( descriptor.Optional ).Any() && descriptor.Tabs.Concat( descriptor.Optional ).Distinct().Count() == descriptor.Tabs.Length + descriptor.Optional.Length,
                        descriptor.Kind + " offers a ribbon twice" );
                    Check( descriptor.Offers( StudioRibbonTab.Compare ) == ( descriptor.Mode == WorkMode.Compare ), descriptor.Kind + " offers Compare outside a comparison" );
                    Check( WorkspaceCatalog.Ribbon( descriptor, StudioRibbonTab.Compare ) == ( descriptor.Mode == WorkMode.Compare ? StudioRibbonTab.Compare : descriptor.First )
                           && WorkspaceCatalog.Ribbon( descriptor, null ) == descriptor.First );
                }
                return Task.CompletedTask;
            } );

        // Issue #470 (shared contextual validation ribbon): the V17 reference shows one Validation ribbon in the Structure,
        // Review, Publishing, Accessibility and Automation workspaces and offers it in Print and Compare, so each context
        // reaches the same validation commands without the EPUB ribbon; Accessibility opens with it.
        await Test( "The shared Validation ribbon is shown or offered in each checking workspace and Accessibility opens with it",
            () =>
            {
                WorkspaceKind[] shown = [ WorkspaceKind.Structure, WorkspaceKind.Review, WorkspaceKind.Publishing, WorkspaceKind.Accessibility, WorkspaceKind.Automation ];
                WorkspaceKind[] offered = [ WorkspaceKind.Print, WorkspaceKind.Compare ];
                foreach ( var descriptor in WorkspaceCatalog.BuiltIn )
                {
                    Check( descriptor.Tabs.Contains( StudioRibbonTab.Validation ) == shown.Contains( descriptor.Kind )
                           && descriptor.Optional.Contains( StudioRibbonTab.Validation ) == offered.Contains( descriptor.Kind ),
                        descriptor.Kind + " shows or offers the Validation ribbon outside the V17 contexts" );
                }
                var accessibility = WorkspaceCatalog.For( WorkspaceKind.Accessibility );
                Check( accessibility.First == StudioRibbonTab.Validation && WorkspaceCatalog.Ribbon( accessibility, null ) == StudioRibbonTab.Validation,
                    "Accessibility does not open with the Validation ribbon" );
                Check( WorkspaceCatalog.Ribbon( WorkspaceCatalog.For( WorkspaceKind.Edit ), StudioRibbonTab.Validation ) == StudioRibbonTab.Home,
                    "Edit keeps its EPUB validation group and must not open a Validation ribbon it does not offer" );
                return Task.CompletedTask;
            } );

        await Test( "A project saved before workspaces existed opens in its work mode's workspace and unusable workspace states are left out",
            () =>
            {
                var legacy = new WorkspaceState
                {
                    Mode = WorkMode.Compare
                };
                Check( legacy.Workspace is null && legacy.ActiveWorkspace == WorkspaceKind.Compare );
                Check( WorkspaceState.Restore( legacy, null, null, false ) is { Workspace: WorkspaceKind.Compare, Surfaces.Count: 0 }, "A legacy comparison did not become the Compare workspace" );
                Check( WorkspaceCatalog.Legacy( WorkMode.Edit ) == WorkspaceKind.Edit && WorkspaceCatalog.Active( WorkspaceKind.Review, WorkMode.Edit ) == WorkspaceKind.Review
                    && WorkspaceCatalog.Active( WorkspaceKind.Review, WorkMode.Compare ) == WorkspaceKind.Compare && WorkspaceCatalog.Active( ( WorkspaceKind ) 99, WorkMode.Edit ) == WorkspaceKind.Edit,
                    "A stored workspace of the other work mode or an unknown one was kept" );

                var saved = new WorkspaceState
                {
                    Mode = WorkMode.Compare,
                    Workspace = WorkspaceKind.Review,
                    Surfaces =
                    {
                        [ WorkspaceKind.Styles ] = new()
                            {
                                RibbonTab = StudioRibbonTab.Review,
                                Layout = WorkspaceLayoutKind.Edit,
                                Preset = new()
                            },
                        [ ( WorkspaceKind ) 99 ] = new(),
                        [ WorkspaceKind.Print ] = new()
                            {
                                Layout = ( WorkspaceLayoutKind ) 99
                            }
                    }
                };
                // Without a revision nothing can be edited, so the stored editing workspace yields to Compare.
                var restored = WorkspaceState.Restore( saved, null, null, false );
                Check( restored.Workspace == WorkspaceKind.Compare && restored.Surfaces.Keys.SequenceEqual( [ WorkspaceKind.Styles ] ), "Unusable workspace states were restored" );
                var styles = restored.Surfaces[ WorkspaceKind.Styles ];
                Check( styles is { RibbonTab: StudioRibbonTab.Compare, Preset: not null } && WorkspaceCatalog.Restorable( WorkspaceCatalog.For( WorkspaceKind.Styles ), styles )
                    && !WorkspaceCatalog.Restorable( WorkspaceCatalog.For( WorkspaceKind.Compare ), styles ) && !WorkspaceCatalog.Restorable( WorkspaceCatalog.For( WorkspaceKind.Styles ), new() ),
                    "A workspace state was restorable in the wrong work mode or without a preset" );
                Check( WorkspaceCatalog.Ribbon( WorkspaceCatalog.For( WorkspaceKind.Styles ), styles.RibbonTab ) == StudioRibbonTab.Styles, "A ribbon the workspace does not offer was selected" );
                return Task.CompletedTask;
            } );
    }
}
