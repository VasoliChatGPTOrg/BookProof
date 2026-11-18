namespace BookProof.Core;

public enum WorkspaceLayoutKind
{
    Edit, Compare, PdfCompare
}

public sealed class WorkspaceToolLayout
{
    private const double DefaultNavigatorWidth = 260;
    private const double MinimumNavigatorWidth = 160;
    private const double DefaultInspectorWidth = 250;
    private const double MinimumInspectorWidth = 180;
    private const double MaximumSideWidth = 520;
    public const double DefaultBottomHeight = 150;
    public const double MinimumBottomHeight = 90;
    private const double MaximumBottomHeight = 400;

    public double NavigatorWidth { get; set; } = DefaultNavigatorWidth;
    public double InspectorWidth { get; set; } = DefaultInspectorWidth;
    public double BottomHeight { get; set; } = DefaultBottomHeight;
    public bool BottomVisible { get; set; } = true;
    public int NavigatorTab { get; set; }
    public int InspectorTab { get; set; }
    public int ToolTab { get; set; }

    public static WorkspaceToolLayout Normalize( WorkspaceToolLayout? value ) => new()
    {
        NavigatorWidth = Bound( value?.NavigatorWidth, MinimumNavigatorWidth, MaximumSideWidth, DefaultNavigatorWidth ),
        InspectorWidth = Bound( value?.InspectorWidth, MinimumInspectorWidth, MaximumSideWidth, DefaultInspectorWidth ),
        BottomHeight = Bound( value?.BottomHeight, MinimumBottomHeight, MaximumBottomHeight, DefaultBottomHeight ),
        BottomVisible = value?.BottomVisible ?? true,
        NavigatorTab = Math.Clamp( value?.NavigatorTab ?? 0, 0, 1 ),
        InspectorTab = Math.Clamp( value?.InspectorTab ?? 0, 0, 2 ),
        ToolTab = Math.Clamp( value?.ToolTab ?? 0, 0, 3 )
    };

    private static double Bound( double? value, double min, double max, double fallback ) =>
        value is { } size && double.IsFinite( size ) ? Math.Clamp( size, min, max ) : fallback;
}

public sealed class WorkspaceSourceLayout
{
    public EditorView Editor { get; set; } = EditorView.Design;
    public bool Stacked { get; set; }
    public double SplitRatio { get; set; } = .5;
}

public sealed class WorkspaceLayoutPreset
{
    public const int CurrentVersion = 1;

    public int Version { get; set; } = CurrentVersion;
    public bool NavigatorPinned { get; set; }
    public bool InspectorPinned { get; set; }
    public bool InspectorHidden { get; set; }
    public bool RibbonCollapsed { get; set; }
    public int RibbonTab { get; set; } = 3;
    public List<double> TwoWayWeights { get; set; } = [ .5, .5 ];
    public List<double> ThreeWayWeights { get; set; } = [ 1d / 3, 1d / 3, 1d / 3 ];
    public WorkspaceDockingState? Docking { get; set; }
    public WorkspaceToolLayout Tools { get; set; } = new();
    public Dictionary<BookSide, WorkspaceSourceLayout> Sources { get; set; } = [];
}

public static class WorkspaceLayouts
{
    public static WorkspaceLayoutKind Current( WorkspaceState state ) => state.Mode == WorkMode.Edit ? WorkspaceLayoutKind.Edit : state.ThreeWay ? WorkspaceLayoutKind.PdfCompare : WorkspaceLayoutKind.Compare;

    public static WorkspaceLayoutPreset Default( WorkspaceLayoutKind kind ) => new()
    {
        RibbonTab = kind == WorkspaceLayoutKind.Edit ? 1 : 3,
        InspectorHidden = kind == WorkspaceLayoutKind.PdfCompare,
        Tools = new()
        {
            NavigatorTab = kind == WorkspaceLayoutKind.Edit ? 1 : 0,
            ToolTab = kind == WorkspaceLayoutKind.Edit ? 1 : 0,
            BottomVisible = kind != WorkspaceLayoutKind.Edit
        },
        Sources = Enum.GetValues<BookSide>().ToDictionary( side => side, side => new WorkspaceSourceLayout() )
    };

    public static WorkspaceLayoutPreset Normalize( WorkspaceLayoutPreset? value, WorkspaceLayoutKind kind )
    {
        if ( value?.Version != WorkspaceLayoutPreset.CurrentVersion )
            return Default( kind );
        var weights = new WorkspaceState
        {
            TwoWayPaneWeights = value.TwoWayWeights,
            ThreeWayPaneWeights = value.ThreeWayWeights
        };
        var result = new WorkspaceLayoutPreset
        {
            Docking = value.Docking is null ? null : WorkspaceDockingState.Normalize( value.Docking ),
            NavigatorPinned = value.NavigatorPinned,
            InspectorPinned = value.InspectorPinned,
            InspectorHidden = value.InspectorHidden,
            RibbonCollapsed = value.RibbonCollapsed,
            RibbonTab = Math.Clamp( value.RibbonTab, 0, 6 ),
            Tools = WorkspaceToolLayout.Normalize( value.Tools ),
            TwoWayWeights = weights.SourcePaneWeights( 2 ).ToList(),
            ThreeWayWeights = weights.SourcePaneWeights( 3 ).ToList()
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
