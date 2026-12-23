using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

namespace Vipl.BookProof.Shell.Panels;

/// <summary>
/// Keeps the document tabs in one row that scrolls (#471). The strip is one row high, so tabs that wrapped into a second
/// row could not be seen or reached. The tab of the shown document stays in view, and the wheel moves the others in.
/// </summary>
internal sealed class DocumentTabScrolling
{
    private const double WheelStep = 60;

    private readonly TabControl _tabs;

    public DocumentTabScrolling( TabControl tabs )
    {
        _tabs = tabs;
        tabs.SelectionChanged += ( _, _ ) => ShowSelected();
        tabs.AddHandler( ScrollViewer.ScrollChangedEvent, ( _, change ) =>
        {
            // A strip that became narrower or got other tabs may have moved the selected one out; a scroll by the user may not.
            if ( change.ExtentDelta != default || change.ViewportDelta != default )
            {
                ShowSelected();
            }
        } );
        tabs.AddHandler( InputElement.PointerWheelChangedEvent, Scroll, RoutingStrategies.Tunnel );
    }

    private void ShowSelected() => ( _tabs.SelectedItem as Control )?.BringIntoView();

    private void Scroll( object? sender, PointerWheelEventArgs wheel )
    {
        if ( ( wheel.Source as Visual )?.FindAncestorOfType<ScrollViewer>( true ) is not { } strip || strip.TemplatedParent != _tabs )
            return;
        var step = wheel.Delta.X + wheel.Delta.Y;
        var end = Math.Max( 0, strip.Extent.Width - strip.Viewport.Width );
        strip.Offset = strip.Offset.WithX( Math.Clamp( strip.Offset.X - step * WheelStep, 0, end ) );
        wheel.Handled = true;
    }
}
