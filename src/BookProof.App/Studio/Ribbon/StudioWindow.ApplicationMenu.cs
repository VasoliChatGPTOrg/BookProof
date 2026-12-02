using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;

namespace BookProof.App;

public sealed partial class StudioWindow
{
    private readonly Flyout _applicationMenu = new()
    {
        Placement = PlacementMode.BottomEdgeAlignedLeft
    };

    private Control HeaderQuickAccess()
    {
        var trigger = Named( "StudioApplicationMenu", Cmd( "application-menu", UiText.ApplicationMenu ) );
        trigger.Content = Row( _ribbon.Mark, Glyph( "chevron-down" ) );
        var actions = new StackPanel();
        foreach ( var ( id, label ) in new[]
        {
            ( "new-project", UiText.NewProject ),
            ( "open-project", UiText.OpenProject ),
            ( "open-revision", UiText.OpenEpub ),
            ( "close-project", UiText.CloseProject ),
            ( "save", UiText.SaveProject ),
            ( "save-project-as", UiText.SaveProjectAs ),
            ( "export", UiText.ExportEPUB ),
            ( "open-original", UiText.OpenOriginalBook ),
            ( "open-pdf", UiText.OpenOriginalPDF ),
            ( "mode-compare", UiText.RibbonStartComparison ),
            ( "project-properties", UiText.ProjectProperties ),
            ( "revert-project", UiText.RevertProject )
        } )
        {
            var button = Cmd( id, label, StudioCommandCatalog.Definitions.Single( entry => entry.Id == id ).Icon, primary: id == "export" );
            button.HorizontalContentAlignment = HorizontalAlignment.Left;
            button.Click += ( _, _ ) => _applicationMenu.Hide();
            actions.Children.Add( button );
        }
        actions.Children.Add( SettingsCommand() );
        var recent = new StackPanel();
        _applicationMenu.Opening += ( _, _ ) =>
        {
            foreach ( var action in actions.Children.OfType<Button>() )
            {
                if ( action.Tag is string id )
                {
                    action.IsEnabled = CommandUnavailable( id ) is null;
                }
            }
            recent.Children.Clear();
            var entries = _runtime.RecentFiles.Read();
            AddRecentSection( recent, UiText.RecentProjects, entries.Where( item => item.Kind == RecentFileKind.Project ) );
            AddRecentSection( recent, UiText.RecentFiles, entries.Where( item => item.Kind != RecentFileKind.Project ) );
        };
        _applicationMenu.Content = new ScrollViewer
        {
            Content = Row( actions, recent )
        };
        AddHandler( KeyDownEvent,
            async ( _, e ) =>
        {
            if ( e.Key == Key.F && e.KeyModifiers == KeyModifiers.Alt )
            {
                e.Handled = true;
                await ExecuteAsync( "application-menu" );
            }
        },
            Avalonia.Interactivity.RoutingStrategies.Tunnel );
        return Row( trigger, IconCommand( "undo", UiText.Undo, "undo" ), IconCommand( "redo", UiText.Redo, "redo" ), IconCommand( "save", UiText.SaveProject, "save" ) );
    }

    private void AddRecentSection( Panel panel, string label, IEnumerable<RecentWorkspaceFile> entries )
    {
        panel.Children.Add( Text( label, "brand" ) );
        var items = entries.ToArray();
        if ( items.Length == 0 )
        {
            panel.Children.Add( Text( UiText.NoRecentFiles, "muted" ) );
        }
        foreach ( var entry in items )
        {
            var button = new Button
            {
                Content = ChromeText( Path.GetFileName( entry.Path ) ),
                HorizontalContentAlignment = HorizontalAlignment.Left
            };
            Describe( button, entry.Path );
            button.Click += async ( _, _ ) =>
            {
                _applicationMenu.Hide();
                await ExecuteAsync( RecentCommand( entry ) );
            };
            panel.Children.Add( button );
        }
    }

    private static string RecentCommand( RecentWorkspaceFile entry ) => $"recent:{entry.Kind}:{entry.Path}";

    private void RegisterApplicationMenu()
    {
        _commandRouter.Register( "application-menu", () => _applicationMenu.ShowAt( _names.Find<Button>( "StudioApplicationMenu" )! ) );
        _commandRouter.Register( "new-project", ResetProjectAsync );
        _commandRouter.Register( "close-project", ResetProjectAsync, () => HasProject ? null : UiText.NoBookSelected );
        _commandRouter.Register( "save-project-as",
            async () =>
        {
            var session = Session;
            if ( await SaveLivePathAsync( FilePatterns.ProjectFileName( session.Project ), FilePatterns.Project ) is { } path && ReplacementSessionCurrent( session ) )
            {
                await SaveProjectToAsync( path );
            }
        },
            () => FileCommandUnavailable( "save" ) );
        _commandRouter.Register( "revert-project",
            async () =>
        {
            var session = Session;
            var path = _liveProjectPath;
            if ( path is not null && await ConfirmLiveReplacementAsync() && ReplacementSessionCurrent( session ) )
            {
                await LoadProjectLiveAsync( path );
            }
        },
            () => _liveProjectPath is null ? UiText.NoSavedProject : null );
        _commandRouter.Register( "project-properties", () => ShowProjectPropertiesAsync(), () => HasProject ? null : UiText.NoBookSelected );
        _commandRouter.RegisterPrefix( "recent:",
            async id =>
        {
            var entry = _runtime.RecentFiles.Read().FirstOrDefault( item => RecentCommand( item ) == id );
            if ( entry is null )
                return;
            await ( entry.Kind switch
            {
                RecentFileKind.Project => LoadProjectLiveAsync( entry.Path, true ),
                RecentFileKind.Pdf => OpenPdfFromPathAsync( entry.Path ),
                _ => OpenBookFromPathAsync( entry.Kind == RecentFileKind.Original ? BookSide.Original : BookSide.Revision, entry.Path )
            } );
        } );
    }

    private bool HasProject => Session.Project.After is not null || Session.Project.Before is not null || !Session.Project.PdfContent.IsDefault;

    private async Task ResetProjectAsync()
    {
        var session = Session;
        if ( !await ConfirmLiveReplacementAsync() || !ReplacementSessionCurrent( session ) )
            return;
        var project = new ReviewProject();
        project.Workspace.Mode = WorkMode.Edit;
        project.Workspace.RibbonTab = StudioRibbonTab.Home;
        await PresentWorkspaceAsync( () => AdoptProject( project, null ), () => RefreshLiveAsync(), UpdateFileCommands );
    }

    private Task ShowProjectPropertiesAsync()
    {
        var project = Session.Project;
        var fields = new[]
        {
            ( UiText.Project, _liveProjectPath ),
            ( UiText.Original, project.Before?.Name ),
            ( UiText.Revision, project.After?.Name ),
            ( UiText.PDF, project.PdfName )
        };
        return new RibbonNoticeDialog( UiText.ProjectProperties,
            string.Join( Environment.NewLine,
                fields.Where( field => field.Item2 is not null ).Select( field => UiText.Format( UiText.SettingsChoice, field.Item1, field.Item2 ) ) ) ).ShowDialog( this );
    }
}
