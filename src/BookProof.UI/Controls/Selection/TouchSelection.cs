using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

namespace Vipl.BookProof.UI.Controls;

/// <summary>
/// Selects text with a finger or a pen (#573) in a control that selects only with the mouse. A tap places the caret, a double tap or a hold selects the
/// word there, and handles below the text move the caret or either end of the selection, as they do in the text boxes of the platform.
/// </summary>
public abstract class TouchSelection
{
    /// <summary>How far outside the visible text the end of a line may stand, whose position a scaled workspace rounds.</summary>
    private const double EdgeTolerance = 1;

    private readonly Control _owner;
    private readonly Control _text;
    private readonly TouchSelectionHandle _caret = new( 0.5 );
    private readonly TouchSelectionHandle _start = new( 1, TouchSelectionHandle.StartOfSelection );
    private readonly TouchSelectionHandle _end = new( 0, TouchSelectionHandle.EndOfSelection );

    /// <summary>The layer above the content of the window while it holds the handles.</summary>
    private TextSelectorLayer? _layer;

    /// <summary>Whether a finger or a pen touched the text last. A mouse and a keyboard select without handles.</summary>
    private bool _touched;

    private Point _press;

    /// <summary>The end of the selection that stays where it is while a finger drags the other one.</summary>
    private int _anchor;

    /// <param name="owner">The control that takes the focus and the keys.</param>
    /// <param name="text">The part of the owner that shows the text. Every point is relative to it.</param>
    protected TouchSelection( Control owner, Control text )
    {
        _owner = owner;
        _text = text;
        owner.AddHandler( InputElement.PointerPressedEvent, ( _, e ) => Notice( e ), RoutingStrategies.Tunnel, true );
        owner.AddHandler( InputElement.KeyDownEvent, ( _, _ ) => LeaveTouch(), RoutingStrategies.Tunnel, true );
        owner.AddHandler( InputElement.TextInputEvent, ( _, _ ) => LeaveTouch(), RoutingStrategies.Tunnel, true );
        owner.GotFocus += ( _, _ ) => Follow();
        owner.LostFocus += ( _, _ ) => Follow();
        text.Tapped += PlaceCaret;
        text.DoubleTapped += SelectTappedWord;
        text.Holding += SelectHeldWord;
        text.DetachedFromVisualTree += ( _, _ ) => Hide();
        _start.Taken += ( _, _ ) => _anchor = Selected.End;
        _end.Taken += ( _, _ ) => _anchor = Selected.Start;
        _caret.Dragged += ( _, tip ) => MoveCaret( tip );
        _start.Dragged += ( _, tip ) => MoveSelectionEnd( tip );
        _end.Dragged += ( _, tip ) => MoveSelectionEnd( tip );
    }

    /// <summary>The selected part of the text. It is empty at the caret when nothing is selected.</summary>
    protected abstract ( int Start, int End ) Selected { get; }

    /// <summary>Whether the text has a caret that a finger can move while nothing is selected.</summary>
    protected virtual bool HasCaret => true;

    /// <summary>Selects from one end to the other, which the finger holds and which stays in view.</summary>
    protected abstract void SelectRange( int anchor, int active );

    /// <summary>The place between two characters that is nearest to a point.</summary>
    protected abstract int? OffsetAt( Point point );

    /// <summary>The word below a point, or null between words.</summary>
    protected abstract ( int Start, int End )? WordAt( Point point );

    /// <summary>The line of the caret at an offset, below which its handle hangs.</summary>
    protected abstract Rect CaretAt( int offset );

    /// <summary>Remembers where a press was and whether a finger made it.</summary>
    protected void Notice( PointerPressedEventArgs e )
    {
        _touched = e.Pointer.Type != PointerType.Mouse;
        _press = e.GetPosition( _text );
        Follow();
    }

    /// <summary>Shows and places the handles, or hides them, after the selection, the focus or the layout has changed.</summary>
    protected void Follow()
    {
        if ( !_touched || !_owner.IsFocused )
        {
            Hide();
            return;
        }

        if ( _layer is null && TextSelectorLayer.GetTextSelectorLayer( _text ) is { } layer )
        {
            _layer = layer;
            layer.Children.AddRange( [ _caret, _start, _end ] );
            _text.LayoutUpdated += PlaceHandles;
        }
        PlaceHandles( null, EventArgs.Empty );
    }

    private void LeaveTouch()
    {
        _touched = false;
        Hide();
    }

    private void PlaceCaret( object? sender, TappedEventArgs e )
    {
        if ( !_touched || !_text.IsEffectivelyVisible || OffsetAt( e.GetPosition( _text ) ) is not { } offset )
            return;
        SelectRange( offset, offset );
        _owner.Focus();
    }

    private void SelectTappedWord( object? sender, TappedEventArgs e )
    {
        if ( _touched )
        {
            SelectWord();
        }
    }

    /// <summary>A hold then asks for the context menu, which is about the word below the finger, or about the selection that the finger holds.</summary>
    private void SelectHeldWord( object? sender, HoldingRoutedEventArgs e )
    {
        if ( _touched && e.HoldingState == HoldingState.Started && !( OffsetAt( _press ) is { } offset && offset > Selected.Start && offset < Selected.End ) )
        {
            SelectWord();
        }
    }

    private void SelectWord()
    {
        if ( !_text.IsEffectivelyVisible || WordAt( _press ) is not var ( start, end ) )
            return;
        SelectRange( start, end );
        _owner.Focus();
    }

    private void MoveCaret( Point tip )
    {
        if ( OffsetAbove( tip ) is { } offset )
        {
            SelectRange( offset, offset );
        }
    }

    private void MoveSelectionEnd( Point tip )
    {
        if ( OffsetAbove( tip ) is { } offset && offset != _anchor )
        {
            SelectRange( _anchor, offset );
        }
    }

    /// <summary>The offset on the line that a handle with this tip hangs from.</summary>
    private int? OffsetAbove( Point tip ) =>
        _layer?.TranslatePoint( tip, _text ) is { } point ? OffsetAt( point.WithY( point.Y - CaretAt( Selected.End ).Height / 2 ) ) : null;

    private void Hide()
    {
        if ( _layer is not { } layer )
            return;
        _layer = null;
        _text.LayoutUpdated -= PlaceHandles;
        layer.Children.RemoveAll( [ _caret, _start, _end ] );
    }

    private void PlaceHandles( object? sender, EventArgs e )
    {
        if ( _layer is not { } layer || _text.GetTransformedBounds() is not { } shown )
            return;
        var ( start, end ) = Selected;
        Place( _caret, HasCaret && start == end, start );
        Place( _start, start != end, start );
        Place( _end, start != end, end );
        return;

        void Place( TouchSelectionHandle handle, bool wanted, int offset )
        {
            var below = wanted ? CaretAt( offset ).BottomLeft : default;
            handle.IsVisible = wanted && shown.Clip.Inflate( EdgeTolerance ).Contains( below.Transform( shown.Transform ) );
            if ( handle.IsVisible && _text.TranslatePoint( below, layer ) is { } tip )
            {
                handle.Tip = tip;
            }
        }
    }
}
