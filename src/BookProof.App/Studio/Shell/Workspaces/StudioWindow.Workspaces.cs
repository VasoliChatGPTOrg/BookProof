using Vipl.BookProof.Shell;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private StudioWorkspaces Workspaces => _runtime.Workspaces;

    private WorkspaceDescriptor ActiveWorkspace => CustomTabs.Descriptor ?? Workspaces.Current( State );

    private ShellSession? WorkspaceSession => SessionParticipants?.Find<ShellSession>();

    private string? WorkspaceUnavailable( WorkspaceKind kind ) => Workspaces.Contains( kind ) && WorkspaceSession is { } view
        ? view.Unavailable( kind, UiText.Lookup ) : ShellText.WorkspaceNotIncluded;

    private WorkspaceActivation Activation => field ??= new( () => _closed ? null : WorkspaceSession, ComparisonSourcesReadyAsync,
        Layouts, () => SelectedRibbonTab, ChangeWorkspaceLayoutAsync, SetActiveEditorAsync, SelectRibbonTab, FocusToolAsync,
        () => LayoutPicker.Refresh(), ShowCustomWorkspace );

    private async Task SwitchWorkspaceAsync( WorkspaceKind kind )
    {
        if ( kind != ActiveWorkspace.Kind )
        {
            if ( !await ActivateWorkspaceAsync( kind ) )
                return;
        }
        else if ( CustomTabs.Workspace is null )
        {
            GlobalStatus.Text = UiText.Format( UiText.WorkspaceAlreadyOpen, StudioWorkspaces.Title( kind ) );
            return;
        }
        else
        {
            LeaveCustomWorkspace();
        }

        GlobalStatus.Text = UiText.Format( ShellText.WorkspaceOpened, StudioWorkspaces.Title( kind ) );
    }

    private async Task<bool> ActivateWorkspaceAsync( WorkspaceKind kind )
    {
        var previous = ActiveWorkspace.Kind;
        if ( kind == previous )
            return true;
        if ( Refused( WorkspaceUnavailable( kind ) ) || !await Activation.SwitchAsync( previous, Workspaces.For( kind ) ) )
            return false;
        _problems.SetContext( State, null );
        TabHeader.Fit();
        LayoutPicker.Refresh();
        UpdateRibbonAvailability();
        return true;
    }
}
