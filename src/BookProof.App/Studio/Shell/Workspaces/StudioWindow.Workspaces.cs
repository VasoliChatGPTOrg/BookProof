using Avalonia.Controls.Primitives;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private const int WorkspaceChoiceColumns = 2;

    private static readonly ( WorkspaceKind Kind, string Command, string Icon )[] WorkspaceCommands =
    [
        ( WorkspaceKind.Edit, "workspace-edit", "edit" ),
        ( WorkspaceKind.Compare, "workspace-compare", "compare" ),
        ( WorkspaceKind.Reading, "workspace-reading", "book" ),
        ( WorkspaceKind.Print, "workspace-print", "document" ),
        ( WorkspaceKind.Structure, "workspace-structure", "outline" ),
        ( WorkspaceKind.Review, "workspace-review", "spelling" ),
        ( WorkspaceKind.Publishing, "workspace-publishing", "export-epub" ),
        ( WorkspaceKind.Styles, "workspace-styles", "stylesheet" ),
        ( WorkspaceKind.References, "workspace-references", "bookmark" ),
        ( WorkspaceKind.Accessibility, "workspace-accessibility", "eye" ),
        ( WorkspaceKind.Automation, "workspace-automation", "layers" ),
        ( WorkspaceKind.Designer, "workspace-designer", "panels" )
    ];

    /// <summary>The open workspace's definition: its work mode and the ribbons it offers.</summary>
    private WorkspaceDescriptor ActiveWorkspace => _customDescriptor ?? WorkspaceCatalog.For( State.ActiveWorkspace );

    private static string WorkspaceTitle( WorkspaceKind kind ) => kind switch
    {
        WorkspaceKind.Compare => UiText.WorkspaceCompareTitle,
        WorkspaceKind.Reading => UiText.WorkspaceReadingTitle,
        WorkspaceKind.Print => UiText.WorkspacePrintTitle,
        WorkspaceKind.Structure => UiText.WorkspaceStructureTitle,
        WorkspaceKind.Review => UiText.WorkspaceReviewTitle,
        WorkspaceKind.Publishing => UiText.WorkspacePublishingTitle,
        WorkspaceKind.Styles => UiText.WorkspaceStylesTitle,
        WorkspaceKind.References => UiText.WorkspaceReferencesTitle,
        WorkspaceKind.Accessibility => UiText.WorkspaceAccessibilityTitle,
        WorkspaceKind.Automation => UiText.WorkspaceAutomationTitle,
        WorkspaceKind.Designer => UiText.WorkspaceDesignerTitle,
        _ => UiText.WorkspaceEditTitle
    };

    /// <summary>Why a workspace cannot open: comparison needs a book source, every other workspace works on the revision.</summary>
    private string? WorkspaceUnavailable( WorkspaceKind kind ) => WorkspaceCatalog.For( kind ).Mode == WorkMode.Compare
        ? WorkspaceLayoutUnavailable( "layout-compare" )
        : RevisionUnavailable();

    /// <summary>The picker's workspace section: every built-in workspace, the open one marked.</summary>
    private UniformGrid WorkspaceChoices( Flyout flyout )
    {
        var grid = new UniformGrid
        {
            Columns = WorkspaceChoiceColumns,
            Classes = { "studio-workspace-choices" }
        };
        foreach ( var ( kind, command, icon ) in WorkspaceCommands )
        {
            var row = GalleryListAction( command, WorkspaceTitle( kind ), icon, flyout );
            row.Name = "StudioWorkspace" + kind;
            row.Classes.AddRange( [ "studio-layout-choice", "studio-workspace-choice" ] );
            row.Classes.Set( "selected", kind == State.ActiveWorkspace );
            grid.Children.Add( row );
        }

        // Workspaces the person keeps follow the built-in ones; each opens over the built-in workspace it was defined on.
        foreach ( var kept in KeptWorkspaces() )
        {
            var row = GalleryListAction( CustomWorkspacePrefix + kept.Id, kept.Name, "panels", flyout );
            row.Classes.AddRange( [ "studio-layout-choice", "studio-workspace-choice", "studio-custom-workspace" ] );
            row.Classes.Set( "selected", kept.Id == _customWorkspace?.Id );
            row.IsEnabled = WorkspaceUnavailable( kept.Base ) is null;
            ToolTip.SetTip( row, UiText.Format( UiText.TwoPartDetail, kept.Name, WorkspaceTitle( kept.Base ) ) );
            grid.Children.Add( row );
        }
        return grid;
    }

    /// <summary>
    /// Opens a workspace over the same session. The workspace being left keeps its ribbon tab and arrangement, and the one
    /// being opened gets its own back; drafts, history, selections and the sources' roles are not part of either.
    /// </summary>
    private async Task SwitchWorkspaceAsync( WorkspaceKind kind )
    {
        var current = State.ActiveWorkspace;
        if ( kind == current )
        {
            GlobalStatus.Text = UiText.Format( UiText.WorkspaceAlreadyOpen, WorkspaceTitle( kind ) );
            return;
        }
        if ( Refused( WorkspaceUnavailable( kind ) ) )
            return;
        var descriptor = WorkspaceCatalog.For( kind );
        if ( descriptor.Mode == WorkMode.Compare && !await ComparisonSourcesReadyAsync().ConfigureAwait(false) )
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
            await ApplyLayoutPresetAsync( saved.Layout, WorkspaceLayouts.Normalize( saved.Preset, saved.Layout ) ).ConfigureAwait(false);
        }
        else
        {
            await OpenDefaultSurfaceAsync( descriptor ).ConfigureAwait(false);
        }

        SelectRibbonTab( WorkspaceCatalog.Ribbon( descriptor, saved?.RibbonTab ) );
        FitRibbonHeader();
        ShowActiveLayoutName();
        UpdateRibbonAvailability();
        GlobalStatus.Text = UiText.Format( UiText.WorkspaceOpened, WorkspaceTitle( kind ) );
    }

    /// <summary>A workspace opened for the first time starts from the arrangement its definition names.</summary>
    private Task OpenDefaultSurfaceAsync( WorkspaceDescriptor descriptor )
    {
        if ( descriptor.Mode == WorkMode.Compare )
            return ChangeWorkspaceLayoutAsync( State.ThreeWay && WorkspaceLayoutUnavailable( "layout-pdf" ) is null ? "layout-pdf" : "layout-compare" );
        return OpenEditingArrangementAsync( EditingArrangements.First( entry => entry.Arrangement == descriptor.Arrangement ).Command );
    }

    private void RegisterWorkspaces()
    {
        foreach ( var ( kind, command, _ ) in WorkspaceCommands )
        {
            _commandRouter.Register( command, () => SwitchWorkspaceAsync( kind ), () => WorkspaceUnavailable( kind ) );
        }

        RegisterCustomWorkspaces();
    }
}
