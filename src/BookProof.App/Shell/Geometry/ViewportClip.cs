using Avalonia.VisualTree;

namespace Vipl.BookProof.App.Shell.Geometry;

/// <summary>The visible part of a drawing surface after ancestor viewport clipping.</summary>
internal static class ViewportClip
{
    internal static Rect VisibleBounds( Control host )
    {
        var visible = new Rect( host.Bounds.Size );
        foreach ( var ancestor in host.GetVisualAncestors().OfType<Control>().Where( control => control is ScrollViewer || control.ClipToBounds ) )
        {
            if ( ancestor.TranslatePoint( default, host ) is { } origin )
            {
                visible = visible.Intersect( new Rect( origin, ancestor.Bounds.Size ) );
            }
        }
        return visible;
    }
}
