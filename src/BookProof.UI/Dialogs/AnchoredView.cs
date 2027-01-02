using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

namespace Vipl.BookProof.UI.Dialogs;

/// <summary>
/// Shows a <see cref="DialogView"/> beside a place of a window, one at a time (#440). The window stays usable: a press outside the view closes it
/// and does what it always does, and so do Escape, scrolling the place away, a new width of its text and a change that takes the place its meaning.
/// </summary>
public sealed class AnchoredView
{
    private readonly Control _owner;
    private readonly Action<Exception> _failed;
    private readonly Popup _popup;
    private Func<bool>? _current;
    private InputElement? _focused;
    private bool _above;

    /// <param name="owner">The window that shows the view and whose keys and scrolling close it.</param>
    /// <param name="failed">Where a failure of work the view started is reported.</param>
    public AnchoredView( Control owner, Action<Exception> failed )
    {
        ( _owner, _failed ) = ( owner, failed );
        // A layer of the window itself behaves the same with native windows and in a single view.
        _popup = new()
        {
            ShouldUseOverlayLayer = true,
            IsLightDismissEnabled = true,
            OverlayDismissEventPassThrough = true
        };
        ( ( ISetLogicalParent ) _popup ).SetParent( owner );
        _popup.Closed += ( _, _ ) => Release();
        owner.AddHandler( InputElement.KeyDownEvent, CloseOnEscape, RoutingStrategies.Tunnel );
        owner.AddHandler( ScrollViewer.ScrollChangedEvent, CloseOnScroll );
        owner.SizeChanged += ( _, _ ) => Place();
    }

    /// <summary>The view shown now.</summary>
    public DialogView? View { get; private set; }

    /// <summary>
    /// Shows a view beside an area of a control; it stays while <paramref name="current"/> says that the place means the same. A view
    /// <paramref name="above"/> the area keeps the lines after it free, as a toolbar over selected text does.
    /// </summary>
    public void Show( DialogView view, Control target, Rect area, Func<bool> current, bool above = false )
    {
        Close();
        ( View, _current, _focused, _above ) = ( view, current, FocusedElement, above );
        view.FailureReport = _failed;
        view.CloseRequested += Close;
        KeyboardNavigation.SetTabNavigation( view, KeyboardNavigationMode.Cycle );
        FlyoutPresenter presenter = new()
        {
            Content = view,
            Classes = { StudioClasses.AnchoredView }
        };
        // The frame carries the classes of its view, so the module of the view can give the frame its own padding.
        presenter.Classes.AddRange( view.Classes );
        // The view scrolls its own parts, so its fields and actions stay in sight.
        ScrollViewer.SetHorizontalScrollBarVisibility( presenter, ScrollBarVisibility.Disabled );
        ScrollViewer.SetVerticalScrollBarVisibility( presenter, ScrollBarVisibility.Disabled );
        ( _popup.PlacementTarget, _popup.PlacementRect, _popup.Child ) = ( target, area, presenter );
        target.SizeChanged += CloseOnNewLines;
        presenter.ApplyStyling();
        view.ApplyStyling();
        Place();
        _popup.IsOpen = true;
        view.ReportOpened();
    }

    /// <summary>Closes the view when its place no longer means what it meant.</summary>
    public void Refresh()
    {
        if ( _current?.Invoke() == false )
        {
            Close();
        }
    }

    public void Close() => _popup.IsOpen = false;

    private InputElement? FocusedElement => TopLevel.GetTopLevel( _owner )?.FocusManager.GetFocusedElement() as InputElement;

    private void Close( object? result ) => Close();

    /// <summary>
    /// The view stands under its area, or above it where only that side has the room. In a window too low for both, such as a phone on its side, it
    /// stands beside the area instead of covering it. It never takes more than the window has now, which is less beside an on-screen keyboard.
    /// </summary>
    private void Place()
    {
        if ( View is not { } view || _popup is not { Child: FlyoutPresenter presenter, PlacementTarget: { } target, PlacementRect: { } area } )
            return;
        if ( InLayer( _owner, new( _owner.Bounds.Size ) ) is not { } window || InLayer( target, area ) is not { } place )
            return;

        var gap = StudioLayout.Number( "AnchoredView.Gap", _owner );
        var room = window.Deflate( gap );
        var free = new Thickness( place.Left - room.Left, place.Top - room.Top, room.Right - place.Right, room.Bottom - place.Bottom ) - new Thickness( gap );
        var frame = presenter.Padding + presenter.BorderThickness;
        var needed = view.MaxHeight + frame.Top + frame.Bottom;
        var low = Math.Max( free.Top, free.Bottom ) < Math.Min( StudioLayout.Number( "AnchoredView.MinimumHeight", _owner ), needed );
        if ( low && Math.Max( free.Left, free.Right ) >= StudioLayout.Number( "AnchoredView.MinimumWidth", _owner ) )
        {
            var after = free.Right >= free.Left;
            // The layer reaches under the keyboard, so the view takes its place from the top of the room that is left.
            Stand( after ? PlacementMode.RightEdgeAlignedTop : PlacementMode.LeftEdgeAlignedTop,
                new( after ? gap : - gap, room.Top - place.Top ),
                new( Math.Max( free.Left, free.Right ), room.Height ) );
            return;
        }

        var under = _above ? free.Top < needed : free.Bottom >= Math.Min( free.Top, needed );
        // The gap stays at the edges of the window too; the layer itself moves a view only as far as the edge.
        var width = double.IsNaN( view.Width ) ? 0 : Math.Min( view.Width + frame.Left + frame.Right, room.Width );
        var left = Math.Max( room.Left, Math.Min( place.Left, room.Right - width ) );
        Stand( under ? PlacementMode.BottomEdgeAlignedLeft : PlacementMode.TopEdgeAlignedLeft,
            new( left - place.Left, under ? gap : - gap ),
            new( room.Width, under ? free.Bottom : free.Top ) );
        return;

        void Stand( PlacementMode side, Point offset, Size largest )
        {
            view.MaxWidth = Math.Max( 0, largest.Width - frame.Left - frame.Right );
            presenter.MaxHeight = Math.Max( 0, largest.Height );
            ( _popup.Placement, _popup.HorizontalOffset, _popup.VerticalOffset ) = ( side, offset.X, offset.Y );
        }
    }

    /// <summary>An area of a control as the layer of the popup has it. The layer keeps its size where a workspace is scaled down to a small screen.</summary>
    private static Rect? InLayer( Visual visual, Rect area ) =>
        TopLevel.GetTopLevel( visual ) is { } top && visual.TransformToVisual( top ) is { } matrix ? area.TransformToAABB( matrix ) : null;

    /// <summary>The focus the view took goes back where it came from, or to the text beside the view when that control is gone.</summary>
    private void Release()
    {
        var ( view, focused, target ) = ( View, _focused, _popup.PlacementTarget );
        ( View, _current, _focused, _popup.Child, _popup.PlacementTarget ) = ( null, null, null, null, null );
        target?.SizeChanged -= CloseOnNewLines;
        view?.Dispose();
        if ( focused is null || FocusedElement is not null )
            return;
        var next = focused.IsEffectivelyVisible ? focused : target?.GetSelfAndVisualDescendants()
            .OfType<InputElement>()
            .FirstOrDefault( element => element is { Focusable: true, IsEffectivelyVisible: true } );
        next?.Focus();
    }

    private void CloseOnEscape( object? sender, KeyEventArgs args )
    {
        if ( View is null || args.Key != Key.Escape )
            return;
        Close();
        args.Handled = true;
    }

    /// <summary>A text of another width breaks its lines elsewhere, as when a phone is turned, so the area no longer holds the place.</summary>
    private void CloseOnNewLines( object? sender, SizeChangedEventArgs args )
    {
        if ( args.WidthChanged )
        {
            Close();
        }
    }

    private void CloseOnScroll( object? sender, ScrollChangedEventArgs args )
    {
        if ( args.OffsetDelta != default && args.Source is Visual scrolled && _popup is { IsOpen: true, PlacementTarget: { } target } && scrolled.IsVisualAncestorOf( target ) )
        {
            Close();
        }
    }
}
