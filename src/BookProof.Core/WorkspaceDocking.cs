namespace BookProof.Core;

public enum ToolDockRegion
{
    Left, Right, Bottom
}
public sealed class FloatingToolBounds
{
    public bool HasPosition
    {
        get; set;
    }
    public double X
    {
        get; set;
    }
    public double Y
    {
        get; set;
    }
    public double Width
    {
        get; set;
    } = 850;
    public double Height
    {
        get; set;
    } = 650;
    public double Scale
    {
        get; set;
    } = 1;
}
public sealed record MonitorWorkArea( double X, double Y, double Width, double Height, double Scale = 1 );
public sealed class DockedToolState
{
    public ToolDockRegion Region
    {
        get; set;
    }
    public int Order
    {
        get; set;
    }
    public bool Hidden
    {
        get; set;
    }
    public bool Floating
    {
        get; set;
    }
    public bool Pinned
    {
        get; set;
    }
    public FloatingToolBounds Bounds
    {
        get; set;
    } = new( );
}
public sealed class WorkspaceDockingState
{
    public const int CurrentVersion = 1;
    public int Version
    {
        get; set;
    } = CurrentVersion;
    public Dictionary<string, DockedToolState> Panes
    {
        get; set;
    } = new( StringComparer.Ordinal );
    public Dictionary<ToolDockRegion, string> Selected
    {
        get; set;
    } = [ ];
    public static readonly ( string Id, ToolDockRegion Region )[ ] Defaults = [ ( "changes", ToolDockRegion.Left ),
( "book", ToolDockRegion.Left ),
( "inspector", ToolDockRegion.Right ),
( "correction", ToolDockRegion.Bottom ),
( "validation", ToolDockRegion.Bottom ),
( "find", ToolDockRegion.Bottom ),
( "pdf-alignment", ToolDockRegion.Bottom ) ];
    public static bool KnownPane( string id )=>Defaults.Any( pane=>pane.Id == id );
    public static WorkspaceDockingState Normalize( WorkspaceDockingState? saved )
    {
        if ( saved?.Version != CurrentVersion )
        {
            saved = null;
        }

        var result = new WorkspaceDockingState( );
        var counts = new Dictionary<ToolDockRegion, int>( );
        foreach ( var ( id, region ) in Defaults )
        {
            var source = saved?.Panes?.GetValueOrDefault( id );
            var order = counts.GetValueOrDefault( region );
            counts[ region ] = order + 1;
            result.Panes[ id ] = new( )
            {
                Region = source != null && Enum.IsDefined( source.Region ) ? source.Region:region,
                Order = Math.Clamp( source?.Order ?? order, 0, 100 ),
                Hidden = source?.Hidden ?? false,
                Floating = source?.Hidden != true && ( source?.Floating ?? false ),
                Pinned = source?.Pinned ?? false,
                Bounds = NormalizeBounds( source?.Bounds )
            };
        }
        foreach ( var region in Enum.GetValues<ToolDockRegion>( ) )
        {
            var id = saved?.Selected?.GetValueOrDefault( region );
            if ( id != null && result.Panes.TryGetValue( id, out var pane ) && pane.Region == region && ! pane.Hidden && ! pane.Floating )
            {
                result.Selected[ region ] = id;
            }
        }
        return result;
    }
    public static FloatingToolBounds NormalizeBounds( FloatingToolBounds? value )=>new( )
    {
        HasPosition = value?.HasPosition ?? false,
        X = Bound( value?.X ?? 0, - 1e7, 1e7, 0 ),
        Y = Bound( value?.Y ?? 0, - 1e7, 1e7, 0 ),
        Width = Bound( value?.Width ?? 850, 340, 2400, 850 ),
        Height = Bound( value?.Height ?? 650, 250, 1800, 650 ),
        Scale = Bound( value?.Scale ?? 1, .5, 8, 1 )
    };
    public static FloatingToolBounds KeepReachable( FloatingToolBounds? value, IReadOnlyList<MonitorWorkArea> screens )
    {
        var bounds = NormalizeBounds( value );
        var areas = screens.Where( area=>new[ ]
        {
            area.X,
            area.Y,
            area.Width,
            area.Height,
            area.Scale
        }.All( double.IsFinite ) && area.Width > 0 && area.Height > 0 && area.Scale > 0 ).ToArray( );
        if ( areas.Length == 0 )
        {
            areas = [ new( 0, 0, 1920, 1080 ) ];
        }

        double Intersection( MonitorWorkArea area )=>Math.Max( 0, Math.Min( bounds.X + bounds.Width * bounds.Scale, area.X + area.Width ) - Math.Max( bounds.X, area.X ) ) * Math.Max( 0, Math.Min( bounds.Y + bounds.Height * bounds.Scale, area.Y + area.Height ) - Math.Max( bounds.Y, area.Y ) );
        var target = areas.OrderByDescending( Intersection ).First( );
        bounds.Scale = target.Scale;
        bounds.Width = Math.Min( bounds.Width, target.Width / target.Scale );
        bounds.Height = Math.Min( bounds.Height, target.Height / target.Scale );
        bounds.X = Math.Clamp( bounds.X, target.X, Math.Max( target.X, target.X + target.Width - bounds.Width * target.Scale ) );
        bounds.Y = Math.Clamp( bounds.Y, target.Y, Math.Max( target.Y, target.Y + target.Height - bounds.Height * target.Scale ) );
        bounds.HasPosition = true;
        return bounds;
    }
    private static double Bound( double value, double min, double max, double fallback )=>double.IsFinite( value ) ? Math.Clamp( value, min, max ):fallback;
}
