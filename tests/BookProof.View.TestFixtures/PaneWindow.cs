using Avalonia.Controls;

namespace Vipl.BookProof.View.TestFixtures;

/// <summary>A docked pane of a module in a window of its own.</summary>
public sealed class PaneWindow( Control pane, NameScope names, string name, Func<Task> settle ) : PaneControls( names.Find<Control>, name, settle ), IDisposable
{
    private readonly Window _window = ViewTestHost.Show( pane, names );

    /// <summary>Hides the pane or shows it again, as a reader closes and opens it.</summary>
    public bool Shown
    {
        set => _window.Content = value ? pane : null;
    }

    public void Dispose() => _window.Close();
}
