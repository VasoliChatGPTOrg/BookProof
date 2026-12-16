namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private QuickAccessMenu QuickAccess => field ??= new( new QuickAccessHost( this ), _runtime.RecentFiles );

    private sealed class QuickAccessHost( StudioWindow window ) : IQuickAccessHost
    {
        public CommandDefinition Definition( string id ) => StudioCommandCatalog.Definitions.Single( entry => entry.Id == id );

        public Button Command( string id, string label, string? icon, bool primary ) => window.Cmd( id, label, icon, primary );

        public Button Icon( string id, string label, string icon ) => window.IconCommand( id, label, icon );

        public Button Settings( string title ) => window.SettingsButton( title );

        public bool Enabled( string id ) => window.CommandUnavailable( id ) is null;

        public void Start( string id ) => window.StartCommand( id );
    }

    private StackPanel HeaderQuickAccess() => QuickAccess.Attach( this,
        Named( "StudioApplicationMenu", Cmd( "application-menu", UiText.ApplicationMenu ) ), _ribbon.Mark, _runtime.ApplicationMenu );

    private void RegisterProjectCommands()
    {
        _commandRouter.Register( "close-project", ResetProjectAsync, () => HasProject ? null : ControlsText.NoBookSelected );
        _commandRouter.Register( "project-properties", ShowProjectPropertiesAsync, () => HasProject ? null : ControlsText.NoBookSelected );
    }

    private void RegisterApplicationMenu()
    {
        _commandRouter.Register( "application-menu", () => QuickAccess.Show( _names.Find<Button>( "StudioApplicationMenu" )! ) );
        _commandRouter.Register( "new-project", ResetProjectAsync );
        _commandRouter.Register( "save-project-as",
            async () =>
        {
            var session = Session;
            if ( await SaveLivePathAsync( FilePatterns.ProjectFileName( session.Project ), FilePatterns.Project ) is { } path && ProjectReader.ReplacementSessionCurrent( session ) )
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
            if ( path is not null && await ProjectReader.ConfirmReplacementAsync() && ProjectReader.ReplacementSessionCurrent( session ) )
            {
                await LoadProjectLiveAsync( path );
            }
        },
            () => _liveProjectPath is null ? UiText.NoSavedProject : null );
        _commandRouter.RegisterPrefix( "recent:",
            async id =>
        {
            var entry = _runtime.RecentFiles.Read().FirstOrDefault( item => QuickAccessMenu.RecentCommand( item ) == id );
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
        if ( !await ProjectReader.ConfirmReplacementAsync() || !ProjectReader.ReplacementSessionCurrent( session ) )
            return;
        var project = new ReviewProject
        {
            Workspace =
            {
                Mode = WorkMode.Edit,
                RibbonTab = StudioRibbonTab.Home
            }
        };
        await PresentWorkspaceAsync( () => AdoptProject( project, null ), RefreshAfterStructureChangeAsync, UpdateFileCommands );
    }

    private Task ShowProjectPropertiesAsync()
    {
        var project = Session.Project;
        var fields = new[]
        {
            ( ShellText.Project, _liveProjectPath ),
            ( ControlsText.Original, project.Before?.Name ),
            ( ControlsText.Revision, project.After?.Name ),
            ( UiText.PDF, project.PdfName )
        };
        return new DialogViewWindow( new RibbonNoticeDialog( ShellText.ProjectProperties,
            string.Join( Environment.NewLine,
                fields.Where( field => field.Item2 is not null ).Select( field => UiText.Format( ShellText.SettingsChoice, field.Item1, field.Item2 ) ) ) ) ).ShowDialog( this );
    }
}
