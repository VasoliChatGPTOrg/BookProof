namespace Vipl.BookProof.Core;

/// <summary>The built-in workspaces: one task purpose each, over the same session, drafts and sources.</summary>
public enum WorkspaceKind
{
    Edit, Compare, Reading, Print, Structure, Review, Publishing, Styles, References, Accessibility, Automation, Designer
}

/// <summary>
/// What one workspace owns and keeps while another is open: its ribbon tab and its arrangement of panels and source
/// views. It holds no document content, so switching never touches drafts, history or selections.
/// </summary>
public sealed class WorkspaceSurfaceState
{
    public StudioRibbonTab? RibbonTab { get; init; }
    public WorkspaceLayoutKind Layout { get; init; }
    public EditingArrangement Arrangement { get; init; }
    public WorkspaceLayoutPreset? Preset { get; init; }
}

/// <summary>
/// A workspace's fixed definition: the work mode it runs in, the ribbon tabs its header shows, the tabs it offers on
/// request, the tab it opens with and the editing arrangement it starts from.
/// </summary>
public sealed record WorkspaceDescriptor( WorkspaceKind Kind,
    WorkMode Mode,
    StudioRibbonTab First,
    ImmutableArray<StudioRibbonTab> Tabs,
    ImmutableArray<StudioRibbonTab> Optional,
    EditingArrangement Arrangement = EditingArrangement.Editing )
{
    /// <summary>Whether the workspace can show the tab at all, in its header or on request.</summary>
    public bool Offers( StudioRibbonTab tab ) => Tabs.Contains( tab ) || Optional.Contains( tab );
}

/// <summary>Owns the built-in workspace definitions, the legacy mode mapping and the rules for stored workspace state.</summary>
public static class WorkspaceCatalog
{
    public static ImmutableArray<WorkspaceDescriptor> BuiltIn { get; } =
    [
        new( WorkspaceKind.Edit,
            WorkMode.Edit,
            StudioRibbonTab.Home,
            [ StudioRibbonTab.Home, StudioRibbonTab.Styles, StudioRibbonTab.Design, StudioRibbonTab.Insert, StudioRibbonTab.References, StudioRibbonTab.Epub, StudioRibbonTab.Proofing, StudioRibbonTab.View ],
            [] ),
        new( WorkspaceKind.Compare,
            WorkMode.Compare,
            StudioRibbonTab.Compare,
            [ StudioRibbonTab.Home, StudioRibbonTab.Proofing, StudioRibbonTab.Compare, StudioRibbonTab.View ],
            [ StudioRibbonTab.Styles, StudioRibbonTab.Design, StudioRibbonTab.Insert, StudioRibbonTab.References, StudioRibbonTab.Epub, StudioRibbonTab.Validation ] ),
        new( WorkspaceKind.Reading,
            WorkMode.Edit,
            StudioRibbonTab.Reading,
            [ StudioRibbonTab.Reading, StudioRibbonTab.Annotations, StudioRibbonTab.View ],
            [],
            EditingArrangement.Reading ),
        new( WorkspaceKind.Print,
            WorkMode.Edit,
            StudioRibbonTab.PageLayout,
            [ StudioRibbonTab.PageLayout, StudioRibbonTab.Typesetting, StudioRibbonTab.Preparation, StudioRibbonTab.BookMatter, StudioRibbonTab.PrintOutput, StudioRibbonTab.View ],
            [ StudioRibbonTab.Validation ] ),
        new( WorkspaceKind.Structure,
            WorkMode.Edit,
            StudioRibbonTab.Epub,
            [ StudioRibbonTab.Epub, StudioRibbonTab.Validation, StudioRibbonTab.View ],
            [ StudioRibbonTab.Home, StudioRibbonTab.Insert, StudioRibbonTab.References, StudioRibbonTab.Proofing ],
            EditingArrangement.Validation ),
        new( WorkspaceKind.Review,
            WorkMode.Edit,
            StudioRibbonTab.Proofing,
            [ StudioRibbonTab.Proofing, StudioRibbonTab.Validation, StudioRibbonTab.View ],
            [ StudioRibbonTab.Home, StudioRibbonTab.Styles, StudioRibbonTab.References, StudioRibbonTab.Epub ],
            EditingArrangement.Proofreading ),
        new( WorkspaceKind.Publishing,
            WorkMode.Edit,
            StudioRibbonTab.Publishing,
            [ StudioRibbonTab.Publishing, StudioRibbonTab.Epub, StudioRibbonTab.Validation, StudioRibbonTab.View ],
            [ StudioRibbonTab.Proofing ] ),
        new( WorkspaceKind.Styles, WorkMode.Edit, StudioRibbonTab.Styles, [ StudioRibbonTab.Styles, StudioRibbonTab.Design, StudioRibbonTab.View ], [ StudioRibbonTab.Home ] ),
        new( WorkspaceKind.References, WorkMode.Edit, StudioRibbonTab.References,
            [ StudioRibbonTab.References, StudioRibbonTab.View ],
            [ StudioRibbonTab.Home, StudioRibbonTab.Insert ] ),
        new( WorkspaceKind.Accessibility, WorkMode.Edit, StudioRibbonTab.Validation,
            [ StudioRibbonTab.Validation, StudioRibbonTab.Proofing, StudioRibbonTab.Epub, StudioRibbonTab.View ],
            [],
            EditingArrangement.Validation ),
        new( WorkspaceKind.Automation,
            WorkMode.Edit,
            StudioRibbonTab.Automation,
            [ StudioRibbonTab.Automation, StudioRibbonTab.Validation, StudioRibbonTab.View ],
            [ StudioRibbonTab.Epub ] ),
        new( WorkspaceKind.Designer, WorkMode.Edit, StudioRibbonTab.View, [ StudioRibbonTab.View ], [] )
    ];

    public static WorkspaceDescriptor For( WorkspaceKind kind ) => BuiltIn.FirstOrDefault( descriptor => descriptor.Kind == kind ) ?? BuiltIn[ 0 ];

    /// <summary>The workspace a project saved before workspaces existed was using: its work mode names it.</summary>
    public static WorkspaceKind Legacy( WorkMode mode ) => mode == WorkMode.Compare ? WorkspaceKind.Compare : WorkspaceKind.Edit;

    /// <summary>The stored workspace when it exists and runs in the current work mode; otherwise the mode's own workspace.</summary>
    public static WorkspaceKind Active( WorkspaceKind? saved, WorkMode mode ) =>
        saved is { } kind && Enum.IsDefined( kind ) && For( kind ).Mode == mode ? kind : Legacy( mode );

    /// <summary>The tab a workspace opens with: the one it last showed while it still offers it, otherwise its first tab.</summary>
    public static StudioRibbonTab Ribbon( WorkspaceDescriptor descriptor, StudioRibbonTab? saved ) =>
        saved is { } tab && descriptor.Offers( WorkspaceTabs.NormalizeRibbon( tab ) ) ? WorkspaceTabs.NormalizeRibbon( tab ) : descriptor.First;

    /// <summary>Whether a stored workspace state can be restored: its layout must belong to the workspace's work mode.</summary>
    public static bool Restorable( WorkspaceDescriptor descriptor, WorkspaceSurfaceState? state ) =>
        state?.Preset is not null && state.Layout == WorkspaceLayoutKind.Edit == ( descriptor.Mode == WorkMode.Edit );

    /// <summary>Reads stored workspace states defensively: unknown workspaces and unusable entries are left out.</summary>
    public static Dictionary<WorkspaceKind, WorkspaceSurfaceState> Normalize( IReadOnlyDictionary<WorkspaceKind, WorkspaceSurfaceState>? saved )
    {
        var surfaces = new Dictionary<WorkspaceKind, WorkspaceSurfaceState>();
        foreach ( var ( kind, state ) in saved ?? new Dictionary<WorkspaceKind, WorkspaceSurfaceState>() )
        {
            if ( state is null || !Enum.IsDefined( kind ) || !Enum.IsDefined( state.Layout ) )
                continue;
            surfaces[ kind ] = new()
            {
                RibbonTab = state.RibbonTab is { } tab && Enum.IsDefined( tab ) ? WorkspaceTabs.NormalizeRibbon( tab ) : null,
                Layout = state.Layout,
                Arrangement = Enum.IsDefined( state.Arrangement ) ? state.Arrangement : EditingArrangement.Editing,
                Preset = state.Preset is null ? null : WorkspaceLayouts.Normalize( state.Preset, state.Layout )
            };
        }
        return surfaces;
    }
}
