namespace Vipl.BookProof.WorkspaceModel;

public enum ToolDockRegion
{
    Left, Right, Bottom
}

public sealed class FloatingToolBounds
{
    internal const int LegacyWidth = 850;
    internal const int LegacyHeight = 650;

    public bool HasPosition { get; set; }
    public double X { get; set; }
    public double Y { get; set; }
    public double Width { get; set; } = LegacyWidth;
    public double Height { get; set; } = LegacyHeight;
    public double Scale { get; set; } = 1;
}

public sealed record MonitorWorkArea( double X, double Y, double Width, double Height, double Scale = 1 );

public sealed class DockedToolState
{
    public ToolDockRegion Region { get; init; }
    public int Order { get; init; }
    public bool Hidden { get; init; }
    public bool Floating { get; set; }
    public bool Pinned { get; init; }
    public FloatingToolBounds Bounds { get; init; } = new();
}

public sealed class WorkspaceDockingState
{
    public const int CurrentVersion = 1;
    public const string ChangesPane = "changes";
    public const string BookPane = "book";
    public const string InspectorPane = "inspector";
    public const string CorrectionPane = "correction";
    public const string ValidationPane = "validation";
    public const string FindPane = "find";
    public const string PdfAlignmentPane = "pdf-alignment";

    private const double MaximumCoordinate = 1e7;
    private const int MaximumPaneOrder = 100;
    private const double MinimumScale = .5;
    private const double MaximumScale = 8;
    private const int MinimumSavedWidth = 340;
    private const int MinimumSavedHeight = 250;
    private const int MaximumSavedWidth = 2400;
    private const int MaximumSavedHeight = 1800;
    private static readonly MonitorWorkArea DefaultWorkArea = new( 0, 0, 1920, 1080 );

    public int Version { get; init; } = CurrentVersion;

    // Reading saved docking replaces these dictionaries through their init accessors. Get-only dictionaries would be
    // populated instead, and a null in a damaged file would then fail with InvalidOperationException rather than the
    // JsonException that the project, preference and workspace file readers recover from.
    public Dictionary<string, DockedToolState> Panes { get; init; } = new( StringComparer.Ordinal );
    public Dictionary<ToolDockRegion, string> Selected { get; init; } = [];

    public static ImmutableArray<( string Id, ToolDockRegion Region )> AdditionalPanes { get; } = [
        ( "styles", ToolDockRegion.Right ),
        ( "issues", ToolDockRegion.Right ),
        ( "bookmarks", ToolDockRegion.Left ),
        ( "source", ToolDockRegion.Bottom ),
        ( "dictionaries", ToolDockRegion.Left ),
        ( "history", ToolDockRegion.Bottom ),
        ( "notes", ToolDockRegion.Right ),
        ( "annotations", ToolDockRegion.Right ),
        ( "publication", ToolDockRegion.Right ),
        ( "automation", ToolDockRegion.Right ) ];

    /// <summary>Reserved project IDs allow an absent module to recover its saved slot on the next open.</summary>
    public static bool IsModulePane( string id )
    {
        const string prefix = "module-";
        return PortableIdentifier.IsValid( id ) && id.Length > prefix.Length && id.StartsWith( prefix, StringComparison.Ordinal );
    }

    public static bool StartsHidden( string id ) => IsModulePane( id ) || AdditionalPanes.Any( pane => pane.Id == id );

    public static ImmutableArray<( string Id, ToolDockRegion Region )> Defaults { get; } = [ ( ChangesPane, ToolDockRegion.Left ),
        ( BookPane, ToolDockRegion.Left ),
        ( InspectorPane, ToolDockRegion.Right ),
        ( CorrectionPane, ToolDockRegion.Bottom ),
        ( ValidationPane, ToolDockRegion.Bottom ),
        ( FindPane, ToolDockRegion.Bottom ),
        ( PdfAlignmentPane, ToolDockRegion.Bottom ),
        .. AdditionalPanes ];

    public static bool KnownPane( string id ) => IsModulePane( id ) || Defaults.Any( pane => pane.Id == id );

    public static WorkspaceDockingState Normalize( WorkspaceDockingState? saved )
    {
        if ( saved?.Version != CurrentVersion )
        {
            saved = null;
        }

        var result = new WorkspaceDockingState();
        var counts = new Dictionary<ToolDockRegion, int>();
        var panes = saved?.Panes;
        var extensions = panes?.Keys.Where( IsModulePane ).Order( StringComparer.Ordinal ) ?? Enumerable.Empty<string>();
        foreach ( var ( id, region ) in Defaults.Concat( extensions.Select( id => ( id, ToolDockRegion.Right ) ) ) )
        {
            var source = panes?.GetValueOrDefault( id );
            var order = counts.GetValueOrDefault( region );
            counts[ region ] = order + 1;
            result.Panes[ id ] = new()
            {
                Region = source is not null && Enum.IsDefined( source.Region ) ? source.Region : region,
                Order = Math.Clamp( source?.Order ?? order, 0, MaximumPaneOrder ),
                Hidden = source?.Hidden ?? StartsHidden( id ),
                Floating = source?.Hidden != true && ( source?.Floating ?? false ),
                Pinned = source?.Pinned ?? false,
                Bounds = NormalizeBounds( source?.Bounds )
            };
        }
        foreach ( var region in Enum.GetValues<ToolDockRegion>() )
        {
            var id = saved?.Selected?.GetValueOrDefault( region );
            if ( id is not null && result.Panes.TryGetValue( id, out var pane ) && pane.Region == region && pane is { Hidden: false, Floating: false } )
            {
                result.Selected[ region ] = id;
            }
        }
        return result;
    }

    public static FloatingToolBounds NormalizeBounds( FloatingToolBounds? value ) => new()
    {
        HasPosition = value?.HasPosition ?? false,
        X = Bound( value?.X ?? 0, - MaximumCoordinate, MaximumCoordinate, 0 ),
        Y = Bound( value?.Y ?? 0, - MaximumCoordinate, MaximumCoordinate, 0 ),
        Width = Bound( value?.Width ?? FloatingToolBounds.LegacyWidth, MinimumSavedWidth, MaximumSavedWidth, FloatingToolBounds.LegacyWidth ),
        Height = Bound( value?.Height ?? FloatingToolBounds.LegacyHeight, MinimumSavedHeight, MaximumSavedHeight, FloatingToolBounds.LegacyHeight ),
        Scale = Bound( value?.Scale ?? 1, MinimumScale, MaximumScale, 1 )
    };

    public static FloatingToolBounds KeepReachable( FloatingToolBounds? value, IReadOnlyList<MonitorWorkArea> screens )
    {
        var bounds = NormalizeBounds( value );
        var areas = screens.Where( area => new[]
        {
            area.X,
            area.Y,
            area.Width,
            area.Height,
            area.Scale
        }.All( double.IsFinite ) && area is { Width: > 0, Height: > 0, Scale: > 0 } ).ToArray();
        if ( areas.Length == 0 )
        {
            areas = [ DefaultWorkArea ];
        }

        var target = areas.OrderByDescending( Intersection ).First();
        bounds.Scale = target.Scale;
        bounds.Width = Math.Min( bounds.Width, target.Width / target.Scale );
        bounds.Height = Math.Min( bounds.Height, target.Height / target.Scale );
        bounds.X = Math.Clamp( bounds.X, target.X, Math.Max( target.X, target.X + target.Width - bounds.Width * target.Scale ) );
        bounds.Y = Math.Clamp( bounds.Y, target.Y, Math.Max( target.Y, target.Y + target.Height - bounds.Height * target.Scale ) );
        bounds.HasPosition = true;
        return bounds;

        double Intersection( MonitorWorkArea area ) => Math.Max( 0, Math.Min( bounds.X + bounds.Width * bounds.Scale, area.X + area.Width ) - Math.Max( bounds.X, area.X ) ) * Math.Max( 0, Math.Min( bounds.Y + bounds.Height * bounds.Scale, area.Y + area.Height ) - Math.Max( bounds.Y, area.Y ) );
    }

    private static double Bound( double value, double min, double max, double fallback ) => double.IsFinite( value ) ? Math.Clamp( value, min, max ) : fallback;
}
