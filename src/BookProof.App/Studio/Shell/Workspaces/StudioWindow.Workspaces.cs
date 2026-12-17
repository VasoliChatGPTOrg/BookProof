using Avalonia.Controls.Primitives;
using Vipl.BookProof.Ribbon;
using Vipl.BookProof.Shell;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private const int WorkspaceChoiceColumns = 2;

    private StudioWorkspaces Workspaces => _runtime.Workspaces;

    private WorkspaceDescriptor ActiveWorkspace => CustomTabs.Descriptor ?? Workspaces.Current( State );

    private ShellSession? WorkspaceSession => SessionParticipants?.Find<ShellSession>();

    private string? WorkspaceUnavailable( WorkspaceKind kind ) => Workspaces.Contains( kind ) && WorkspaceSession is { } view
        ? view.Unavailable( kind, UiText.Lookup ) : ShellText.WorkspaceNotIncluded;

    /// <summary>The picker's workspace section: every built-in workspace, the open one marked.</summary>
    private UniformGrid WorkspaceChoices( Flyout flyout )
    {
        var grid = new UniformGrid
        {
            Columns = WorkspaceChoiceColumns
        };
        foreach ( var ( kind, command, icon ) in Workspaces.Choices )
        {
            var row = WorkspaceChoice( command, StudioWorkspaces.Title( kind ), icon, flyout );
            row.Name = "StudioWorkspace" + kind;
            row.Classes.Set( StudioClasses.Selected, kind == ActiveWorkspace.Kind );
            grid.Children.Add( row );
        }

        foreach ( var template in _runtime.WorkspaceTemplates )
        {
            AddChoice( template, TemplatePrefix, ReferenceEquals( template, CustomTabs.Workspace ) );
        }
        foreach ( var kept in KeptWorkspaces() )
        {
            AddChoice( kept, CustomWorkspacePrefix, !TemplateSelected && kept.Id == CustomTabs.Workspace?.Id );
        }
        return grid;

        void AddChoice( CustomWorkspace workspace, string prefix, bool selected )
        {
            var row = WorkspaceChoice( prefix + workspace.Id, workspace.Name, "panels", flyout );
            row.Classes.Add( StudioClasses.Markers.CustomWorkspace );
            row.Classes.Set( StudioClasses.Selected, selected );
            row.IsEnabled = WorkspaceUnavailable( workspace.Base ) is null;
            ToolTip.SetTip( row, UiText.Format( ControlsText.TwoPartDetail, workspace.Name, StudioWorkspaces.Title( workspace.Base ) ) );
            grid.Children.Add( row );
        }
    }

    private Button WorkspaceChoice( string command, string title, string icon, Flyout flyout )
    {
        var label = Text( title );
        label.TextWrapping = TextWrapping.Wrap;
        var content = new Grid
        {
            ColumnDefinitions = new( "Auto,*" ),
            ColumnSpacing = StudioLayout.Number( "Panel.InlineGap", this ),
            Children = { Glyph( icon ), At( label, 0, 1 ) }
        };
        var row = GalleryListAction( command, title, flyout, content );
        row.Classes.AddRange( [ StudioClasses.LayoutChoice, StudioClasses.Markers.WorkspaceChoice ] );
        return row;
    }

    private WorkspaceActivation Activation => field ??= new( () => _closed ? null : WorkspaceSession, ComparisonSourcesReadyAsync,
        Layouts, () => SelectedRibbonTab, ChangeWorkspaceLayoutAsync, SetActiveEditorAsync, SelectRibbonTab, FocusToolAsync,
        () => LayoutPicker.Refresh(), ShowCustomWorkspace );

    private async Task SwitchWorkspaceAsync( WorkspaceKind kind )
    {
        if ( kind == ActiveWorkspace.Kind )
        {
            GlobalStatus.Text = UiText.Format( UiText.WorkspaceAlreadyOpen, StudioWorkspaces.Title( kind ) );
            return;
        }
        if ( await ActivateWorkspaceAsync( kind ) )
        {
            GlobalStatus.Text = UiText.Format( ShellText.WorkspaceOpened, StudioWorkspaces.Title( kind ) );
        }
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
