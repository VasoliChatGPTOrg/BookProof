using Avalonia.Input;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private readonly Flyout _applicationMenu = new()
    {
        Placement = PlacementMode.BottomEdgeAlignedLeft,
        FlyoutPresenterClasses = { "studio-gallery-flyout" }
    };

    /// <summary>The application menu's command sections in reading order.</summary>
    private static ( string Caption, ( string Id, string Label )[] Commands )[] ApplicationMenuSections() =>
    [
        ( UiText.Project, [ ( "new-project", UiText.NewProject ), ( "open-project", UiText.OpenProject ), ( "open-revision", UiText.OpenEpub ), ( "close-project", UiText.CloseProject ) ] ),
        ( UiText.MenuSaveAndExport, [ ( "save", UiText.SaveProject ), ( "save-project-as", UiText.SaveProjectAs ), ( "export", UiText.ExportEPUB ) ] ),
        ( UiText.MenuSources, [ ( "open-original", UiText.OpenOriginalBook ), ( "open-pdf", UiText.OpenOriginalPDF ) ] ),
        ( UiText.MenuApplication, [ ( "project-properties", UiText.ProjectProperties ), ( "revert-project", UiText.RevertProject ) ] ),
        ( UiText.Workspace, [ ( "mode-compare", UiText.RibbonStartComparison ) ] )
    ];

    private StackPanel HeaderQuickAccess()
    {
        var trigger = Named( "StudioApplicationMenu", Cmd( "application-menu", UiText.ApplicationMenu ) );
        trigger.Content = Row( _ribbon.Mark, Glyph( "chevron-down" ) );
        var actions = new StackPanel
        {
            Classes = { "studio-application-commands" }
        };
        foreach ( var ( caption, commands ) in ApplicationMenuSections() )
        {
            actions.Children.Add( PropertySection( caption ) );
            foreach ( var ( id, label ) in commands )
            {
                actions.Children.Add( ApplicationMenuCommand( id, label ) );
            }

            // Settings open their own choices and close the Application section.
            if ( caption == UiText.MenuApplication )
            {
                var settings = WithCommandMenu( Cmd( "settings", UiText.Settings, "settings" ),
                    SettingsChoices() );
                settings.Classes.Add( "studio-application-command" );
                actions.Children.Add( settings );
            }
        }

        var recent = new StackPanel
        {
            Classes = { "studio-application-recent" }
        };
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
        var columns = new Grid
        {
            ColumnDefinitions = new( "Auto,Auto,*" ),
            Classes = { "studio-application-menu" },
            Children =
            {
                actions,
                At( new Border
                {
                    Classes = { "studio-application-divider" }
                }, 0, 1 ),
                At( recent, 0, 2 )
            }
        };
        _applicationMenu.Content = new ScrollViewer
        {
            Content = columns
        };
        AddHandler( KeyDownEvent,
            ( _, e ) => Events.Start( async () =>
        {
            if ( e is { Key: Key.F, KeyModifiers: KeyModifiers.Alt } )
            {
                e.Handled = true;
                await ExecuteAsync( "application-menu" ).ConfigureAwait(false);
            }
        } ),
            Avalonia.Interactivity.RoutingStrategies.Tunnel );
        return Row( trigger, IconCommand( "undo", UiText.Undo, "undo" ), IconCommand( "redo", UiText.Redo, "redo" ), IconCommand( "save", UiText.SaveProject, "save" ) );
    }

    /// <summary>A menu row: the command's icon and name, and its shortcut at the right edge when it has one.</summary>
    private Button ApplicationMenuCommand( string id, string label )
    {
        var definition = StudioCommandCatalog.Definitions.Single( entry => entry.Id == id );
        // Export remains the emphasized action of the menu.
        var button = Cmd( id, label, definition.Icon, primary: id == "export" );
        button.Classes.Add( "studio-application-command" );
        if ( definition.Shortcut?.ToString() is { Length: > 0 } shortcut )
        {
            // The icon and name leave the button before they join the row that also holds the shortcut.
            var name = ( Control ) button.Content!;
            button.Content = null;
            button.Content = new Grid
            {
                ColumnDefinitions = new( "*,Auto" ),
                Children =
                {
                    name, At( Text( shortcut, "muted" ), 0, 1 )
                }
            };
        }

        button.Click += ( _, _ ) => _applicationMenu.Hide();
        return button;
    }

    private void AddRecentSection( Panel panel, string label, IEnumerable<RecentWorkspaceFile> entries )
    {
        panel.Children.Add( Text( label, "application-recent-title" ) );
        var items = entries.ToArray();
        if ( items.Length == 0 )
        {
            panel.Children.Add( Text( UiText.NoRecentFiles, "muted" ) );
        }
        foreach ( var entry in items )
        {
            var project = entry.Kind == RecentFileKind.Project;
            var name = new StackPanel
            {
                Children =
                {
                    ChromeText( Path.GetFileNameWithoutExtension( entry.Path ), "strong" ),
                    ChromeText( project ? UiText.BookProofProject : Path.GetFileName( entry.Path ), "muted" )
                }
            };
            var button = new Button
            {
                Content = new Grid
                {
                    ColumnDefinitions = new( "Auto,*,Auto" ),
                    Children =
                    {
                        Glyph( project ? "document" : "book" ), At( name, 0, 1 ), At( Glyph( "chevron-right" ), 0, 2 )
                    }
                },
                Classes = { "studio-command", "studio-application-recent-item" }
            };
            Describe( button, entry.Path );
            button.Click += ( _, _ ) => Events.Start( async () =>
            {
                _applicationMenu.Hide();
                await ExecuteAsync( RecentCommand( entry ) ).ConfigureAwait(false);
            } );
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
            if ( await SaveLivePathAsync( FilePatterns.ProjectFileName( session.Project ), FilePatterns.Project ).ConfigureAwait(false) is { } path && ReplacementSessionCurrent( session ) )
            {
                await SaveProjectToAsync( path ).ConfigureAwait(false);
            }
        },
            () => FileCommandUnavailable( "save" ) );
        _commandRouter.Register( "revert-project",
            async () =>
        {
            var session = Session;
            var path = _liveProjectPath;
            if ( path is not null && await ConfirmLiveReplacementAsync().ConfigureAwait(false) && ReplacementSessionCurrent( session ) )
            {
                await LoadProjectLiveAsync( path ).ConfigureAwait(false);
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
            } ).ConfigureAwait(false);
        } );
    }

    private bool HasProject => Session.Project.After is not null || Session.Project.Before is not null || !Session.Project.PdfContent.IsDefault;

    private async Task ResetProjectAsync()
    {
        var session = Session;
        if ( !await ConfirmLiveReplacementAsync().ConfigureAwait(false) || !ReplacementSessionCurrent( session ) )
            return;
        var project = new ReviewProject();
        project.Workspace.Mode = WorkMode.Edit;
        project.Workspace.RibbonTab = StudioRibbonTab.Home;
        await PresentWorkspaceAsync( () => AdoptProject( project, null ), () => RefreshLiveAsync(), UpdateFileCommands ).ConfigureAwait(false);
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
