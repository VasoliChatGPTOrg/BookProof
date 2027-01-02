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

        public IReadOnlyList<string> Samples { get; } = [ "revision.epub", "original.html", "source.pdf" ];

        public Task OpenSampleAsync( string name ) => window.OpenSampleAsync( name );

        public void Start( string id ) => window.StartCommand( id );
    }

    private StackPanel HeaderQuickAccess() => QuickAccess.Attach( this,
        Named( "StudioApplicationMenu", Cmd( "application-menu", ShellText.ApplicationMenu ) ), _ribbon.Mark, _runtime.ApplicationMenu );

    private void RegisterProjectCommands()
    {
        _commandRouter.Register( ShellModule.AssistantPrivacy,
            () => WorkspaceSession?.Assistant is { } access
                ? access.EditPrivacyAsync( () => DialogViewWindow.ShowAsync<AssistantPrivacySettings?>( this, new AssistantPrivacyDialog( access ) ) )
                : Task.CompletedTask,
            () => WorkspaceSession?.Assistant.Available == true ? null : ControlsText.NoBookSelected );
        ProjectLifecycleCommands commands = new( () => Session, () => _liveProjectPath, ProjectReader.ReplacementSessionCurrent,
            () => ProjectReader.ConfirmReplacementAsync() );
        commands.Register( _commandRouter,
            new(
                project => PresentWorkspaceAsync( () => AdoptProject( project, null ), RefreshAfterStructureChangeAsync, UpdateFileCommands ),
                project => SaveLivePathAsync( FilePatterns.ProjectFileName( project ), FilePatterns.Project ),
                SaveProjectToAsync,
                Writes.SaveProjectCopyAsync,
                path => LoadProjectLiveAsync( path ),
                () => FileCommandUnavailable( ProjectFileCommands.Save ),
                message => DialogViewWindow.ShowAsync<object?>( this, new RibbonNoticeDialog( ShellText.ProjectProperties, message ) ),
                UiText.PDF,
                () => PdfPages.Scan.SourcePath ) );
    }

    private void RegisterApplicationMenu() =>
        QuickAccess.Register( _commandRouter, OpenRecentAsync );
}
