namespace BookProof.Core;

public enum WorkspaceLayoutKind
{
    Edit, Compare, PdfCompare
}
public sealed class WorkspaceToolLayout
{
    public double NavigatorWidth
    {
        get; set;
    } = 260;
    public double InspectorWidth
    {
        get; set;
    } = 250;
    public double BottomHeight
    {
        get; set;
    } = 150;
    public bool BottomVisible
    {
        get; set;
    } = true;
    public int NavigatorTab
    {
        get; set;
    }
    public int InspectorTab
    {
        get; set;
    }
    public int ToolTab
    {
        get; set;
    }
    public static WorkspaceToolLayout Normalize( WorkspaceToolLayout? value )=>new( )
    {
        NavigatorWidth = Bound( value?.NavigatorWidth ?? 260, 160, 520, 260 ),
        InspectorWidth = Bound( value?.InspectorWidth ?? 250, 180, 520, 250 ),
        BottomHeight = Bound( value?.BottomHeight ?? 150, 90, 400, 150 ),
        BottomVisible = value?.BottomVisible ?? true,
        NavigatorTab = Math.Clamp( value?.NavigatorTab ?? 0, 0, 1 ),
        InspectorTab = Math.Clamp( value?.InspectorTab ?? 0, 0, 2 ),
        ToolTab = Math.Clamp( value?.ToolTab ?? 0, 0, 3 )
    };
    private static double Bound( double value, double min, double max, double fallback )=>double.IsFinite( value ) ? Math.Clamp( value, min, max ):fallback;
}
public sealed class WorkspaceSourceLayout
{
    public EditorView Editor
    {
        get; set;
    } = EditorView.Design;
    public bool Stacked
    {
        get; set;
    }
    public double SplitRatio
    {
        get; set;
    } = .5;
}
public sealed class WorkspaceLayoutPreset
{
    public const int CurrentVersion = 1;
    public int Version
    {
        get; set;
    } = CurrentVersion;
    public bool NavigatorPinned
    {
        get; set;
    }
    public bool InspectorPinned
    {
        get; set;
    }
    public bool InspectorHidden
    {
        get; set;
    }
    public bool RibbonCollapsed
    {
        get; set;
    }
    public int RibbonTab
    {
        get; set;
    } = 3;
    public List<double> TwoWayWeights
    {
        get; set;
    } = [ .5, .5 ];
    public List<double> ThreeWayWeights
    {
        get; set;
    } = [ 1d / 3, 1d / 3, 1d / 3 ];
    public WorkspaceDockingState? Docking
    {
        get; set;
    }
    public WorkspaceToolLayout Tools
    {
        get; set;
    } = new( );
    public Dictionary<BookSide, WorkspaceSourceLayout> Sources
    {
        get; set;
    } = [ ];
}
public static class WorkspaceLayouts
{
    public static WorkspaceLayoutKind Current( WorkspaceState state )=>state.Mode == WorkMode.Edit ? WorkspaceLayoutKind.Edit:state.ThreeWay ? WorkspaceLayoutKind.PdfCompare:WorkspaceLayoutKind.Compare;
    public static WorkspaceLayoutPreset Default( WorkspaceLayoutKind kind )=>new( )
    {
        RibbonTab = kind == WorkspaceLayoutKind.Edit ? 1:3,
        InspectorHidden = kind == WorkspaceLayoutKind.PdfCompare,
        Tools = new( )
        {
            NavigatorTab = kind == WorkspaceLayoutKind.Edit ? 1:0,
            ToolTab = kind == WorkspaceLayoutKind.Edit ? 1:0,
            BottomVisible = kind != WorkspaceLayoutKind.Edit
        },
        Sources = Enum.GetValues<BookSide>( ).ToDictionary( side=>side, side=>new WorkspaceSourceLayout( ) )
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
            Docking = value.Docking == null ? null:WorkspaceDockingState.Normalize( value.Docking ),
            NavigatorPinned = value.NavigatorPinned,
            InspectorPinned = value.InspectorPinned,
            InspectorHidden = value.InspectorHidden,
            RibbonCollapsed = value.RibbonCollapsed,
            RibbonTab = Math.Clamp( value.RibbonTab, 0, 6 ),
            Tools = WorkspaceToolLayout.Normalize( value.Tools ),
            TwoWayWeights = weights.SourcePaneWeights( 2 ).ToList( ),
            ThreeWayWeights = weights.SourcePaneWeights( 3 ).ToList( )
        };
        foreach ( var side in Enum.GetValues<BookSide>( ) )
        {
            var source = value.Sources?.GetValueOrDefault( side );
            result.Sources[ side ] = new( )
            {
                Editor = source != null && Enum.IsDefined( source.Editor ) ? source.Editor:EditorView.Design,
                Stacked = source?.Stacked ?? false,
                SplitRatio = source != null && double.IsFinite( source.SplitRatio ) ? Math.Clamp( source.SplitRatio, .15, .85 ):.5
            };
        }
        return result;
    }
    public static Dictionary<WorkspaceLayoutKind, WorkspaceLayoutPreset> NormalizePresets( IReadOnlyDictionary<WorkspaceLayoutKind, WorkspaceLayoutPreset>? values )
    {
        var result = new Dictionary<WorkspaceLayoutKind, WorkspaceLayoutPreset>( );
        if ( values == null )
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
