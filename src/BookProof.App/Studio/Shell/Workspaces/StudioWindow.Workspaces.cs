using Avalonia.Controls.Primitives;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private const int WorkspaceChoiceColumns = 2;

    private StudioWorkspaces Workspaces => _runtime.Workspaces;

    private WorkspaceDescriptor ActiveWorkspace => _customDescriptor ?? Workspaces.Current( State );

    /// <summary>Why a workspace cannot open: comparison needs a book source, every other workspace works on the revision.</summary>
    private string? WorkspaceUnavailable( WorkspaceKind kind ) => !Workspaces.Contains( kind ) ? UiText.WorkspaceNotIncluded
        : Workspaces.For( kind ).Mode == WorkMode.Compare
        ? WorkspaceLayoutUnavailable( "layout-compare" )
        : RevisionUnavailable();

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

        // Workspaces the person keeps follow the built-in ones; each opens over the built-in workspace it was defined on.
        foreach ( var kept in KeptWorkspaces() )
        {
            var row = WorkspaceChoice( CustomWorkspacePrefix + kept.Id, kept.Name, "panels", flyout );
            row.Classes.Add( StudioClasses.Markers.CustomWorkspace );
            row.Classes.Set( StudioClasses.Selected, kept.Id == _customWorkspace?.Id );
            row.IsEnabled = WorkspaceUnavailable( kept.Base ) is null;
            ToolTip.SetTip( row, UiText.Format( UiText.TwoPartDetail, kept.Name, StudioWorkspaces.Title( kept.Base ) ) );
            grid.Children.Add( row );
        }
        return grid;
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
        if ( descriptor.Mode == WorkMode.Compare && !await ComparisonSourcesReadyAsync() )
            return;

        CaptureWorkspaceReading();
        CancelSynchronization();
        ActiveSourceCompletion?.Close();
        ShowCustomWorkspace( null );
        State.Surfaces[ current ] = new()
        {
            RibbonTab = SelectedRibbonTab,
            Layout = WorkspaceLayouts.Current( State ),
            Arrangement = State.EditingArrangement,
            Preset = CaptureLayoutPreset()
        };
        State.Workspace = kind;
        State.Mode = descriptor.Mode;
        var saved = State.Surfaces.GetValueOrDefault( kind );
        if ( WorkspaceCatalog.Restorable( descriptor, saved ) && WorkspaceLayoutUnavailable( LayoutCommand( saved!.Layout ) ) is null )
        {
            State.EditingArrangement = saved.Arrangement;
            await ApplyLayoutPresetAsync( saved.Layout, WorkspaceLayouts.Normalize( saved.Preset, saved.Layout ) );
        }
        else
        {
            await OpenDefaultSurfaceAsync( descriptor );
        }

        _problems.SetContext( State, null );
        SelectRibbonTab( WorkspaceCatalog.Ribbon( descriptor, saved?.RibbonTab ) );
        FitRibbonHeader();
        ShowActiveLayoutName();
        UpdateRibbonAvailability();
        GlobalStatus.Text = UiText.Format( UiText.WorkspaceOpened, StudioWorkspaces.Title( kind ) );
    }

    /// <summary>A workspace opened for the first time starts from the arrangement its definition names.</summary>
    private Task OpenDefaultSurfaceAsync( WorkspaceDescriptor descriptor ) =>
        descriptor.Mode == WorkMode.Compare
            ? ChangeWorkspaceLayoutAsync( State.ThreeWay && WorkspaceLayoutUnavailable( "layout-pdf" ) is null ? "layout-pdf" : "layout-compare" )
            : OpenEditingArrangementAsync( EditingArrangements.First( entry => entry.Arrangement == descriptor.Arrangement ).Command );
}
