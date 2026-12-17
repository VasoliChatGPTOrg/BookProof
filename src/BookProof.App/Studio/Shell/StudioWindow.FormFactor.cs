using Vipl.BookProof.Ribbon.Rendering;
using Vipl.BookProof.Shell.Themes;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private WorkspaceFormFactor? _formFactor;

    /// <summary>The rebuild of the open documents after the form factor changed while they were shown.</summary>
    internal Task FormFactorRefreshTask { get; private set; } = Task.CompletedTask;

    /// <summary>
    /// Issue #573: lays the workspace out for the form factor whose metrics its view now provides. A phone lowers the
    /// window's minimum to the phone's own width, so the workspace is shown at 100 % instead of being scaled down; the
    /// geometry that the workspace read when it was built is read again, and open documents are rebuilt when the form
    /// factor changes after they were shown.
    /// </summary>
    internal void ApplyFormFactor( WorkspaceFormFactor formFactor )
    {
        var changed = _formFactor is { } previous && previous != formFactor;
        _formFactor = formFactor;
        var phone = formFactor == WorkspaceFormFactor.Phone;
        MinWidth = phone ? Math.Min( Options.Window.MinimumWidth, StudioLayout.Number( "Workspace.PhoneMinimumWidth", this ) ) : Options.Window.MinimumWidth;
        MinHeight = phone ? Math.Min( Options.Window.MinimumHeight, StudioLayout.Number( "Workspace.PhoneMinimumHeight", this ) ) : Options.Window.MinimumHeight;
        RibbonInput.ApplyRibbonHeight();
        _document.Root.RowDefinitions[ 0 ].Height = StudioLayout.Rows( "Document.Rows", this )[ 0 ].Height;
        RefreshRibbonMetrics();
        ApplyResponsiveWorkspace();
        if ( changed && StartupTask.IsCompleted && !Mockup )
        {
            Events.Start( () => FormFactorRefreshTask = RebuildForFormFactorAsync() );
        }
    }

    /// <summary>
    /// Rebuilds the open documents with the new metrics; the ribbon measures its groups again afterwards, because the
    /// rebuild also refills the controls of its galleries and choices.
    /// </summary>
    private async Task RebuildForFormFactorAsync()
    {
        await RefreshAfterStructureChangeAsync();
        RefreshRibbonMetrics();
    }

    private void RefreshRibbonMetrics()
    {
        foreach ( var strip in Ribbon.Items.Concat( TabHeader.ContextTabs ).OfType<TabItem>().Select( tab => tab.Content ).OfType<RibbonStrip>() )
        {
            strip.RefreshMetrics();
        }
    }
}
