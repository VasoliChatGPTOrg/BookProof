namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private EpubStructureEditor<Window> StructureEditor => field ??= new( new StructureHost( this ), new PackageCommands( () => Session, UiText.Lookup ) );

    private void RegisterMetadataCommands() => StructureEditor.RegisterPackage( _commandRouter );

    private void RegisterContentsCommands() => StructureEditor.RegisterContents( _commandRouter );

    private sealed class StructureHost( StudioWindow window ) : IEpubStructureHost<Window>
    {
        public EditingSession Session => window.Session;

        public Window Owner => window;

        public IEpubStructureDialogs<Window> Dialogs => window.Dialogs;

        public bool Closed => window._closed;

        public string ContentsTitle => ControlsText.Contents;

        public string BookTitle => UiText.Book;

        public Task<string?> PickResourceAsync( string title, string[] patterns ) => window.PickLiveAsync( title, patterns );

        public Task<ImmutableArray<byte>> ReadResourceAsync( string file ) => window.Storage.ReadResourceAsync( file, CancellationToken.None );

        public string? Status
        {
            get => window.GlobalStatus.Text;
            set => window.GlobalStatus.Text = value;
        }

        public bool IsExpected( Exception failure ) => CommandFailurePolicy.IsExpected( failure );

        public void Report( Exception failure, string operation, string context ) => window.ShowOperationFailure( failure, operation, context );

        public void FollowUp( string command ) => window.TrackStarted( window.RunAfterCurrentCommandAsync( command ) );

        public Task OpenAsync( DocumentLocation location ) => window.OpenExplorerLocationAsync( location );

        public Task RefreshAsync() => window.RefreshAfterStructureChangeAsync();

        public async Task<Func<Task>?> PrepareCoverAsync( EditingSession session, BookCoverChoice choice )
        {
            if ( !choice.Import )
            {
                return () => session.SetCoverAsync( choice.Path, null );
            }

            var file = await window.Storage.PickAsync( window.StorageProvider, EpubStructureText.ImportCoverImage, [ .. ImageAsset.FilePatterns ] );
            if ( file is null )
                return null;
            var asset = await window.Storage.ReadImageAsync( file, CancellationToken.None );
            return () => session.SetCoverAsync( choice.Path, asset );
        }
    }
}
