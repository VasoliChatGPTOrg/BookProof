using Avalonia.Controls.Metadata;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.VisualTree;

namespace Vipl.BookProof.UI.Controls;

/// <summary>The mark below the text that a finger drags to move the caret or one end of a <see cref="TouchSelection"/>.</summary>
[ PseudoClasses( StartOfSelection, EndOfSelection ) ]
public sealed class TouchSelectionHandle : TemplatedControl
{
    internal const string StartOfSelection = ":start";
    internal const string EndOfSelection = ":end";

    /// <summary>
    /// The part of its width that a handle stands left of its tip. It hangs below the caret, before the start or after the end of a selection, so that
    /// the handles of a short word do not cover each other.
    /// </summary>
    private readonly double _overhang;

    /// <summary>Where the finger took the handle, seen from its tip.</summary>
    private Vector _grip;

    internal TouchSelectionHandle( double overhang, string? role = null )
    {
        _overhang = overhang;
        if ( role is not null )
        {
            PseudoClasses.Add( role );
        }
    }

    internal event EventHandler? Taken;

    /// <summary>Raised with the point where the tip would follow the finger.</summary>
    internal event EventHandler<Point>? Dragged;

    /// <summary>The point of the layer where the handle touches the text.</summary>
    internal Point Tip
    {
        get;
        set
        {
            field = value;
            Canvas.SetLeft( this, value.X - Width * _overhang );
            Canvas.SetTop( this, value.Y );
        }
    }

    protected override void OnPointerPressed( PointerPressedEventArgs e )
    {
        base.OnPointerPressed( e );
        _grip = e.GetPosition( this.GetVisualParent() ) - Tip;
        e.Pointer.Capture( this );
        e.Handled = true;
        Taken?.Invoke( this, EventArgs.Empty );
    }

    protected override void OnPointerMoved( PointerEventArgs e )
    {
        base.OnPointerMoved( e );
        if ( !ReferenceEquals( e.Pointer.Captured, this ) )
            return;
        e.Handled = true;
        Dragged?.Invoke( this, e.GetPosition( this.GetVisualParent() ) - _grip );
    }
}
