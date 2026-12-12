namespace Vipl.BookProof.Tests;

internal sealed partial class CoreSuite
{
    private async Task WorkspaceCatalogChecks()
    {
        // #432 and #647: pre-workspace layout files keep their original defaults without loading a Studio package.
        await Test( "Legacy layouts keep their original initial tabs and optional ribbons in either mode",
            () =>
            {
                var editing = WorkspaceCatalog.LegacyLayout( WorkMode.Edit );
                var comparison = WorkspaceCatalog.LegacyLayout( WorkMode.Compare );
                Check( editing is { Kind: WorkspaceKind.Edit, Mode: WorkMode.Edit, First: StudioRibbonTab.Home, Optional.Length: 0 } );
                Check( comparison is { Kind: WorkspaceKind.Compare, Mode: WorkMode.Compare, First: StudioRibbonTab.Compare } );
                Check( WorkspaceCatalog.Ribbon( editing, StudioRibbonTab.Validation ) == StudioRibbonTab.Home
                    && WorkspaceCatalog.Ribbon( comparison, StudioRibbonTab.Validation ) == StudioRibbonTab.Validation );
                return Task.CompletedTask;
            } );

        // #430 and #647: restoration of a known project must be independent of the packages installed by the reader.
        await Test( "Every stored workspace is retained only in its own work mode",
            () =>
            {
                foreach ( var kind in Enum.GetValues<WorkspaceKind>() )
                {
                    var comparison = kind == WorkspaceKind.Compare;
                    Check( WorkspaceCatalog.ModeFor( kind ) == ( comparison ? WorkMode.Compare : WorkMode.Edit ) );
                    Check( WorkspaceCatalog.Active( kind, WorkMode.Edit ) == ( comparison ? WorkspaceKind.Edit : kind ) );
                    Check( WorkspaceCatalog.Active( kind, WorkMode.Compare ) == WorkspaceKind.Compare );
                }
                return Task.CompletedTask;
            } );

        // #430 restored states in Core before #647 moved the live layouts to workspace packages.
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
                var styleLayout = new WorkspaceDescriptor( WorkspaceKind.Styles, WorkMode.Edit, StudioRibbonTab.Styles,
                    [ StudioRibbonTab.Styles, StudioRibbonTab.Design, StudioRibbonTab.View ], [ StudioRibbonTab.Home ] );
                var styles = restored.Surfaces[ WorkspaceKind.Styles ];
                Check( styles is { RibbonTab: StudioRibbonTab.Compare, Preset: not null } && WorkspaceCatalog.Restorable( styleLayout, styles )
                    && !WorkspaceCatalog.Restorable( WorkspaceCatalog.LegacyLayout( WorkMode.Compare ), styles ) && !WorkspaceCatalog.Restorable( styleLayout, new() ),
                    "A workspace state was restorable in the wrong work mode or without a preset" );
                Check( WorkspaceCatalog.Ribbon( styleLayout, styles.RibbonTab ) == StudioRibbonTab.Styles, "A ribbon the workspace does not offer was selected" );
                return Task.CompletedTask;
            } );
    }
}
