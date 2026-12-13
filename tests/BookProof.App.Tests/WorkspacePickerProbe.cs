using Avalonia.LogicalTree;
using Vipl.BookProof.App.Themes;

namespace Vipl.BookProof.App.Tests;

/// <summary>Opens the actual header flyout for the desktop and single-view picker checks (#647).</summary>
internal sealed class WorkspacePickerProbe : IDisposable
{
    private readonly Flyout _panel;

    internal WorkspacePickerProbe( StudioWindow studio )
    {
        var button = studio.GetVisualDescendants().OfType<Button>().Single( control => control.Classes.Contains( StudioClasses.LayoutPicker ) );
        _panel = ( Flyout ) button.Flyout!;
        _panel.ShowAt( button );
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
    }

    internal Control Content => ( Control ) _panel.Content!;

    internal IEnumerable<Button> Choices => Content.GetLogicalDescendants().OfType<Button>()
        .Where( row => row.Classes.Contains( StudioClasses.Markers.WorkspaceChoice ) );

    public void Dispose() => _panel.Hide();
}
