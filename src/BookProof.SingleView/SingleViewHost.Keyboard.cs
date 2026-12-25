using Avalonia.Controls.Platform;
using Avalonia.Controls.Presenters;
using Avalonia.VisualTree;
using AvaloniaEdit.Editing;
using Vipl.BookProof.SourceEditing;

namespace Vipl.BookProof.App;

// Issue #573: the on-screen keyboard lies over the view, which the system neither moves nor resizes for it.
public sealed partial class SingleViewHost
{
    /// <summary>Platforms round the edge of the keyboard to whole pixels.</summary>
    private const double KeyboardEdgeTolerance = 1;

    private IInputPane? _inputPane;

    /// <summary>The height at the bottom of the view that the on-screen keyboard covers.</summary>
    private double _keyboardHeight;

    protected override void OnAttachedToVisualTree( VisualTreeAttachmentEventArgs e )
    {
        base.OnAttachedToVisualTree( e );
        _inputPane = TopLevel.GetTopLevel( this )?.InputPane;
        _inputPane?.StateChanged += FollowKeyboard;
    }

    protected override void OnDetachedFromVisualTree( VisualTreeAttachmentEventArgs e )
    {
        _inputPane?.StateChanged -= FollowKeyboard;
        _inputPane = null;
        _keyboardHeight = 0;
        base.OnDetachedFromVisualTree( e );
    }

    /// <summary>
    /// Fits the windows into the height that the keyboard leaves and brings the caret above it. A keyboard that floats above the view covers none of its edges; a
    /// person moves it away from the text.
    /// </summary>
    internal void FollowKeyboard( object? sender, InputPaneStateEventArgs e )
    {
        var docked = e.NewState == InputPaneState.Open && e.EndRect.Bottom >= FullSize.Height - Padding.Bottom - KeyboardEdgeTolerance;
        _keyboardHeight = docked ? Math.Max( 0, FullSize.Height - e.EndRect.Top ) : 0;
        FitWindows();
        if ( docked )
        {
            ShowCaret();
        }
    }

    /// <summary>
    /// The edges of the view that a window leaves free. The typing goes to the front dialog, and to any window while no dialog is open, so the workspace behind a
    /// dialog does not move for the keyboard.
    /// </summary>
    private Thickness CoveredEdges( Panel layer )
    {
        var behindDialog = _layers.Any( other => other.Key.IsModal && other.Value.IsVisible && Children.IndexOf( other.Value ) > Children.IndexOf( layer ) );
        return behindDialog ? Padding : new( Padding.Left, Padding.Top, Padding.Right, Math.Max( Padding.Bottom, _keyboardHeight ) );
    }

    /// <summary>Scrolls the text with the focus until its caret stands above the keyboard.</summary>
    private void ShowCaret()
    {
        UpdateLayout();
        switch ( TopLevel.GetTopLevel( this )?.FocusManager?.GetFocusedElement() )
        {
            case TextArea code:
                CodeSurface.ShowCaret( code );
                break;
            case TextBox box when box.FindDescendantOfType<TextPresenter>() is { } text:
                text.BringIntoView( text.CursorRectangle );
                break;
        }
    }
}
