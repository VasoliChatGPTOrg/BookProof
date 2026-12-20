using Vipl.BookProof.Shell;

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
        Named( "StudioApplicationMenu", Cmd( "application-menu", ShellText.ApplicationMenu ) ), _ribbon.Mark, _runtime.ApplicationMenu );

    private void RegisterProjectCommands()
    {
        ProjectLifecycleCommands commands = new( () => Session, () => _liveProjectPath, ProjectReader.ReplacementSessionCurrent,
            () => ProjectReader.ConfirmReplacementAsync() );
        commands.Register( _commandRouter,
            new(
                project => PresentWorkspaceAsync( () => AdoptProject( project, null ), RefreshAfterStructureChangeAsync, UpdateFileCommands ),
                project => SaveLivePathAsync( FilePatterns.ProjectFileName( project ), FilePatterns.Project ),
                SaveProjectToAsync,
                path => LoadProjectLiveAsync( path ),
                () => FileCommandUnavailable( ProjectFileCommands.Save ),
                message => new DialogViewWindow( new RibbonNoticeDialog( ShellText.ProjectProperties, message ) ).ShowDialog( this ),
                UiText.PDF ) );
    }

    private void RegisterApplicationMenu()
    {
        _commandRouter.Register( "application-menu", () => QuickAccess.Show( _names.Find<Button>( "StudioApplicationMenu" )! ) );
        QuickAccess.RegisterRecent( _commandRouter, path => LoadProjectLiveAsync( path, true ), OpenPdfFromPathAsync, OpenBookFromPathAsync );
    }
}
