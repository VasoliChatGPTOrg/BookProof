using TextEditor = AvaloniaEdit.TextEditor;

namespace Vipl.BookProof.App.Tests;

public abstract partial class GuiSuite
{
    // Issue #388 (read-only Original/PDF refuse), shared with #394: the startup demo in three-way mode with the read-only PDF focused
    // by a click on its zoom control, so a command's refusal there is checked through the real focus.
    private protected StudioWindow PdfFocusedDemo()
    {
        var demo = StartupDemo();
        Execute( demo, "three-way" );
        demo.UpdateLayout();
        var zoom = demo.Commands[ "pdf-zoom-in" ].OfType<Button>().Single();
        ClickAt( demo, zoom.TranslatePoint( new Point( 10, 10 ), demo )!.Value );
        return demo;
    }

    /// <summary>Clicks the named button of a window as the reader does.</summary>
    private protected static void ClickNamed( Window window, string name ) => Find<Button>( window, name ).RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
}
