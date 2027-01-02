namespace Vipl.BookProof.WorkspaceModel;

public enum WorkspaceLayoutKind
{
    Edit, Compare, PdfCompare
}

/// <summary>The arrangement of the editing workspace a project was last using; comparisons are told apart by their sources.</summary>
public enum EditingArrangement
{
    Editing, Reading, SourceEditing, Proofreading, Validation
}

public sealed class WorkspaceToolLayout
{
    public const double DefaultNavigatorWidth = 260;
    private const double MinimumNavigatorWidth = 160;
    public const double DefaultInspectorWidth = 250;
    private const double MinimumInspectorWidth = 180;
    private const double MaximumSideWidth = 520;
    public const double DefaultBottomHeight = 150;
    public const double MinimumBottomHeight = 90;
    private const double MaximumBottomHeight = 400;

    public double NavigatorWidth { get; set; } = DefaultNavigatorWidth;
    public double InspectorWidth { get; set; } = DefaultInspectorWidth;
    public double BottomHeight { get; set; } = DefaultBottomHeight;
    public bool BottomVisible { get; init; } = true;
    public NavigatorTool NavigatorTab { get; init; }
    public InspectorTab InspectorTab { get; init; }
    public BottomTool ToolTab { get; set; }

    public static WorkspaceToolLayout Normalize( WorkspaceToolLayout? value ) => new()
    {
        NavigatorWidth = Bound( value?.NavigatorWidth, MinimumNavigatorWidth, MaximumSideWidth, DefaultNavigatorWidth ),
        InspectorWidth = Bound( value?.InspectorWidth, MinimumInspectorWidth, MaximumSideWidth, DefaultInspectorWidth ),
        BottomHeight = Bound( value?.BottomHeight, MinimumBottomHeight, MaximumBottomHeight, DefaultBottomHeight ),
        BottomVisible = value?.BottomVisible ?? true,
        NavigatorTab = WorkspaceTabs.Clamp( value?.NavigatorTab ?? default ),
        InspectorTab = WorkspaceTabs.Clamp( value?.InspectorTab ?? default ),
        ToolTab = WorkspaceTabs.Clamp( value?.ToolTab ?? default )
    };

    private static double Bound( double? value, double min, double max, double fallback ) =>
        value is { } size && double.IsFinite( size ) ? Math.Clamp( size, min, max ) : fallback;
}

public sealed class WorkspaceSourceLayout
{
    public EditorView Editor { get; set; } = EditorView.Design;
    public bool Stacked { get; init; }
    public double SplitRatio { get; init; } = .5;
}

public sealed class WorkspaceLayoutPreset
{
    public const int CurrentVersion = 1;

    public int Version { get; init; } = CurrentVersion;
    public bool NavigatorPinned { get; set; }
    public bool InspectorPinned { get; init; }
    public bool InspectorHidden { get; set; }
    public bool RibbonCollapsed { get; init; }
    public StudioRibbonTab RibbonTab { get; init; } = StudioRibbonTab.Compare;
    public List<double> TwoWayWeights { get; set; } = [ .5, .5 ];
    public List<double> ThreeWayWeights { get; init; } = [ 1d / 3, 1d / 3, 1d / 3 ];

    /// <summary>
    /// The widths of the Revision and the print preview (#591, #688). Only an Edit layout has them, because the preview stands in no other;
    /// null leaves the widths as they are, as does a layout saved before they were part of it.
    /// </summary>
    public List<double>? PrintPreviewWeights { get; init; }

    public WorkspaceDockingState? Docking { get; init; }
    public WorkspaceToolLayout Tools { get; init; } = new();
    public Dictionary<BookSide, WorkspaceSourceLayout> Sources { get; init; } = [];
}

public static class WorkspaceLayouts
{
    /// <summary>The work mode required by a built-in or saved layout, independent of its panel settings.</summary>
    public static WorkMode Mode( WorkspaceLayoutKind kind ) => kind == WorkspaceLayoutKind.Edit ? WorkMode.Edit : WorkMode.Compare;

    public static WorkspaceLayoutKind Current( WorkspaceState state ) => state.Mode == WorkMode.Edit ? WorkspaceLayoutKind.Edit : state.ThreeWay ? WorkspaceLayoutKind.PdfCompare : WorkspaceLayoutKind.Compare;

    public static WorkspaceLayoutPreset Default( WorkspaceLayoutKind kind ) => new()
    {
        RibbonTab = WorkspaceTabs.DefaultRibbon( Mode( kind ) ),
        InspectorHidden = kind == WorkspaceLayoutKind.PdfCompare,
        PrintPreviewWeights = kind == WorkspaceLayoutKind.Edit ? [ .5, .5 ] : null,
        Tools = new()
        {
            NavigatorTab = WorkspaceTabs.DefaultNavigator( Mode( kind ) ),
            ToolTab = WorkspaceTabs.DefaultBottom( Mode( kind ) ),
            BottomVisible = kind != WorkspaceLayoutKind.Edit
        },
        Sources = Enum.GetValues<BookSide>().ToDictionary( side => side, _ => new WorkspaceSourceLayout() )
    };

    public static WorkspaceLayoutPreset Normalize( WorkspaceLayoutPreset? value, WorkspaceLayoutKind kind )
    {
        if ( value?.Version != WorkspaceLayoutPreset.CurrentVersion )
            return Default( kind );
        var weights = new WorkspaceState
        {
            TwoWayPaneWeights = value.TwoWayWeights,
            ThreeWayPaneWeights = value.ThreeWayWeights,
            PrintPreviewPaneWeights = value.PrintPreviewWeights ?? []
        };
        var result = new WorkspaceLayoutPreset
        {
            Docking = value.Docking is null ? null : WorkspaceDockingState.Normalize( value.Docking ),
            NavigatorPinned = value.NavigatorPinned,
            InspectorPinned = value.InspectorPinned,
            InspectorHidden = value.InspectorHidden,
            RibbonCollapsed = value.RibbonCollapsed,
            RibbonTab = WorkspaceTabs.NormalizeRibbon( value.RibbonTab ),
            Tools = WorkspaceToolLayout.Normalize( value.Tools ),
            TwoWayWeights = [ .. weights.SourcePaneWeights( 2 ) ],
            ThreeWayWeights = [ .. weights.SourcePaneWeights( 3 ) ],
            PrintPreviewWeights = kind == WorkspaceLayoutKind.Edit && value.PrintPreviewWeights is not null ? [ .. weights.PrintPreviewWeights() ] : null
        };
        foreach ( var side in Enum.GetValues<BookSide>() )
        {
            var source = value.Sources?.GetValueOrDefault( side );
            result.Sources[ side ] = new()
            {
                Editor = source is not null && Enum.IsDefined( source.Editor ) ? source.Editor : EditorView.Design,
                Stacked = source?.Stacked ?? false,
                SplitRatio = DocumentViewState.NormalizeSplit( source?.SplitRatio ?? DocumentViewState.BalancedSplitRatio )
            };
        }
        return result;
    }

    public static Dictionary<WorkspaceLayoutKind, WorkspaceLayoutPreset> NormalizePresets( IReadOnlyDictionary<WorkspaceLayoutKind, WorkspaceLayoutPreset>? values )
    {
        var result = new Dictionary<WorkspaceLayoutKind, WorkspaceLayoutPreset>();
        if ( values is null )
            return result;
        foreach ( var ( kind, value ) in values )
        {
            if ( Enum.IsDefined( kind ) )
            {
                result[ kind ] = Normalize( value, kind );
            }
        }

        return result;
    }
}
