using Avalonia.Controls.Primitives;
using Vipl.BookProof.Ribbon;
using Vipl.BookProof.Ribbon.Workspaces;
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

    /// <summary>
    /// Opens a workspace over the same session. The workspace being left keeps its ribbon tab and arrangement, and the one
    /// being opened gets its own back; drafts, history, selections and the sources' roles are not part of either.
    /// </summary>
    private async Task SwitchWorkspaceAsync( WorkspaceKind kind )
    {
        var current = ActiveWorkspace.Kind;
        if ( kind == current )
        {
            GlobalStatus.Text = UiText.Format( UiText.WorkspaceAlreadyOpen, StudioWorkspaces.Title( kind ) );
            return;
        }
        if ( Refused( WorkspaceUnavailable( kind ) ) )
            return;
        var descriptor = Workspaces.For( kind );
        var change = WorkspaceSession?.Prepare( descriptor );
        if ( change is null || descriptor.Mode == WorkMode.Compare && !await ComparisonSourcesReadyAsync() || !change.IsCurrent )
            return;

        CaptureWorkspaceReading();
        CancelSynchronization();
        ActiveSourceCompletion?.Close();
        ShowCustomWorkspace( null );
        WorkspaceSurfaceState outgoing = new()
        {
            RibbonTab = SelectedRibbonTab,
            Layout = WorkspaceLayouts.Current( State ),
            Arrangement = State.EditingArrangement,
            Preset = Arrangement.Capture()
        };
        if ( !change.TryEnter( current, outgoing, out var saved ) )
            return;
        if ( WorkspaceCatalog.Restorable( descriptor, saved ) && WorkspaceLayoutUnavailable( LayoutCommand( saved!.Layout ) ) is null )
        {
            State.EditingArrangement = saved.Arrangement;
            await Arrangement.ApplyAsync( saved.Layout, WorkspaceLayouts.Normalize( saved.Preset, saved.Layout ) );
        }
        else
        {
            await OpenDefaultSurfaceAsync( descriptor );
        }

        if ( !change.IsCurrent )
            return;
        _problems.SetContext( State, null );
        SelectRibbonTab( WorkspaceCatalog.Ribbon( descriptor, saved?.RibbonTab ) );
        TabHeader.Fit();
        LayoutPicker.Refresh();
        UpdateRibbonAvailability();
        GlobalStatus.Text = UiText.Format( ShellText.WorkspaceOpened, StudioWorkspaces.Title( kind ) );
    }

    /// <summary>A workspace opened for the first time starts from the arrangement its definition names.</summary>
    private Task OpenDefaultSurfaceAsync( WorkspaceDescriptor descriptor ) =>
        descriptor.Mode == WorkMode.Compare
            ? ChangeWorkspaceLayoutAsync( State.ThreeWay && CanUsePdfLayout ? "layout-pdf" : "layout-compare" )
            : OpenEditingArrangementAsync( WorkspaceLayoutChoice.Active( WorkspaceLayoutKind.Edit, descriptor.Arrangement ).Id );
}
