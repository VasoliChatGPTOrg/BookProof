using Avalonia.LogicalTree;
using Avalonia.VisualTree;

namespace Vipl.BookProof.UI.Controls;

/// <summary>
/// Lets a removed view leave the memory (#63). A Viewbox, and so every icon and every scroll bar, shows its content in an inner control. Avalonia 12.2.1 styles that
/// control when it measures it but never tells it that it has left the window. Its styles then go on listening to the classes of the window, so the window
/// holds every page it has replaced, and with it the book, until it closes.
/// </summary>
public static class RemovedViewboxes
{
    /// <summary>Applies to every Viewbox of the application, also in the templates of controls. The application calls this once when it starts.</summary>
    public static void ReleaseStyles() => StyledElement.ParentProperty.Changed.AddClassHandler<Viewbox>( ( box, _ ) =>
    {
        box.DetachedFromLogicalTree -= ReleaseInnerControl;
        box.DetachedFromLogicalTree += ReleaseInnerControl;
    } );

    /// <summary>A control gives up its styles when it leaves the tree, which it can do only after it has entered it.</summary>
    private static void ReleaseInnerControl( object? sender, LogicalTreeAttachmentEventArgs args )
    {
        foreach ( ILogical inner in ( ( Viewbox ) sender! ).GetVisualChildren() )
        {
            inner.NotifyAttachedToLogicalTree( args );
            inner.NotifyDetachedFromLogicalTree( args );
        }
    }
}
