using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Input;

namespace Vipl.BookProof.App.Review.Overview;

/// <summary>A two-track map of the visible committed hunks. Selecting a mark uses the Changes panel's navigation.</summary>
internal sealed partial class ChangeOverview : Control
{
    private const int PageChanges = 10;
    private const double EdgeInset = 3;
    private const double MinimumMarkWidth = 2;

    [ StyledProperty ]
    public partial IBrush? Surface { get; set; }

    [ StyledProperty ]
    public partial IBrush? OriginalInk { get; set; }

    [ StyledProperty ]
    public partial IBrush? RevisionInk { get; set; }

    [ StyledProperty ]
    public partial IBrush? OutlineInk { get; set; }

    private readonly Action<TextChange> _navigate;
    private int _selected = - 1;
    private bool _attached;

    internal ChangeOverviewData Data { get; private set; } = ChangeOverviewData.Empty;
    internal int BandsDrawn { get; private set; }

    internal ChangeOverview( Action<TextChange> navigate )
    {
        _navigate = navigate;
        Focusable = true;
        ClipToBounds = true;
        Cursor = new Cursor( StandardCursorType.Hand );
        AttachedToVisualTree += ( _, _ ) => _attached = true;
        DetachedFromVisualTree += ( _, _ ) => _attached = false;
        AutomationProperties.SetHelpText( this, UiText.ChangeOverviewHelp );
        Select( null, UiText.ChangeOverviewEmpty );
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new ControlAutomationPeer( this );

    internal void Show( ChangeOverviewData data )
    {
        Data = data;
        _selected = - 1;
        InvalidateVisual();
    }

    internal void Select( TextChange? change, string description )
    {
        _selected = - 1;
        for ( var index = 0; index < Data.Entries.Length; index ++ )
        {
            if ( Data.Entries[ index ].Change.Number != change?.Number )
                continue;
            _selected = index;
            break;
        }

        AutomationProperties.SetName( this, UiText.Format( UiText.ChangeOverviewAccessible, description ) );
        ToolTip.SetTip( this, description );
        InvalidateVisual();
    }

    protected override void OnPropertyChanged( AvaloniaPropertyChangedEventArgs change )
    {
        base.OnPropertyChanged( change );
        if ( change.Property == SurfaceProperty || change.Property == OriginalInkProperty || change.Property == RevisionInkProperty || change.Property == OutlineInkProperty || change.Property == IsFocusedProperty )
        {
            InvalidateVisual();
        }
    }

    public override void Render( DrawingContext context )
    {
        var width = Math.Max( 0, Bounds.Width - EdgeInset * 2 );
        var height = Bounds.Height;
        if ( width <= 0 || height <= 0 )
            return;
        context.DrawRectangle( Surface, null, new Rect( Bounds.Size ) );
        BandsDrawn = 0;
        DrawTrack( context, Data.Before, OriginalInk, width, height / 4, height / 4 );
        DrawTrack( context, Data.After, RevisionInk, width, height * 3 / 4, height / 4 );
        if ( _selected >= 0 && OutlineInk is not null )
        {
            var entry = Data.Entries[ _selected ];
            var pen = new Pen( OutlineInk, 2 );
            context.DrawLine( pen, new( EdgeInset + entry.Before.Center * width, height / 4 ), new( EdgeInset + entry.After.Center * width, height * 3 / 4 ) );
            foreach ( var ( range, center ) in new[]
            {
                ( entry.Before, height / 4 ), ( entry.After, height * 3 / 4 )
            } )
            {
                context.DrawRectangle( null, pen, Mark( range.Start, range.End, width, center, height / 3 ) );
            }
        }

        if ( IsFocused && OutlineInk is not null )
        {
            context.DrawRectangle( null,
                new Pen( OutlineInk, 2 ),
                new Rect( 1, 1, Math.Max( 0, Bounds.Width - 2 ), Math.Max( 0, height - 2 ) ) );
        }
    }

    private void DrawTrack( DrawingContext context, ImmutableArray<OverviewBand> bands, IBrush? ink, double width, double center, double height )
    {
        var edge = OutlineInk is null ? null : new Pen( OutlineInk, 1 );
        if ( edge is not null )
        {
            context.DrawLine( edge, new( EdgeInset, center ), new( EdgeInset + width, center ) );
        }
        var outline = ink is null ? null : new Pen( ink, 1 );
        foreach ( var band in bands )
        {
            var mark = Mark( band.Start, band.End, width, center, height );
            context.DrawRectangle( band.Anchor ? null : ink, outline, mark );
            if ( band.Reviewed && edge is not null )
            {
                context.DrawLine( edge, mark.BottomLeft, mark.TopRight );
            }

            BandsDrawn ++;
        }
    }

    private static Rect Mark( double start, double end, double width, double center, double height ) => new(
        EdgeInset + Math.Min( start * width, Math.Max( 0, width - MinimumMarkWidth ) ),
        center - height / 2,
        Math.Max( MinimumMarkWidth, ( end - start ) * width ),
        height );

    protected override void OnPointerPressed( PointerPressedEventArgs e )
    {
        base.OnPointerPressed( e );
        if ( !IsEffectivelyEnabled || !_attached || !e.GetCurrentPoint( this ).Properties.IsLeftButtonPressed )
            return;
        var point = e.GetPosition( this );
        var position = Math.Clamp( ( point.X - EdgeInset ) / Math.Max( 1, Bounds.Width - EdgeInset * 2 ), 0, 1 );
        if ( Data.Nearest( position, point.Y < Bounds.Height / 2 ) is not { } entry )
            return;
        Focus();
        e.Handled = true;
        _navigate( entry.Change );
    }

    protected override void OnKeyDown( KeyEventArgs e )
    {
        base.OnKeyDown( e );
        if ( !IsEffectivelyEnabled || !_attached || Data.Entries.Length == 0 || e.KeyModifiers != KeyModifiers.None )
            return;
        var index = e.Key switch
        {
            Key.Up or Key.Left => _selected < 0 ? 0 : _selected - 1,
            Key.Down or Key.Right => _selected + 1,
            Key.PageUp => _selected - PageChanges,
            Key.PageDown => _selected + PageChanges,
            Key.Home => 0,
            Key.End => Data.Entries.Length - 1,
            Key.Enter or Key.Space => Math.Max( 0, _selected ),
            _ => ( int? ) null
        };
        if ( index is not { } target )
            return;
        e.Handled = true;
        _navigate( Data.Entries[ Math.Clamp( target, 0, Data.Entries.Length - 1 ) ].Change );
    }
}
