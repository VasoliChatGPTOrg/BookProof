using Avalonia.Controls;

namespace Vipl.BookProof.View.TestFixtures;

/// <summary>Hosts a named view on the dispatcher supplied by the test runner.</summary>
public static class ViewTestHost
{
    /// <summary>Show the view with its registered names just as a dialog host does, on the module's headless platform.</summary>
    public static Window Show( Control view, NameScope names )
    {
        var window = new Window
        {
            Content = view
        };
        NameScope.SetNameScope( window, names );
        window.Show();
        return window;
    }
}
