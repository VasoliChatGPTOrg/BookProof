namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private EpubStructureEditor<Window> StructureEditor => field ??= new( new StructureHost( this ), new PackageCommands( () => Session, UiText.Lookup ) );

    private void RegisterMetadataCommands() => StructureEditor.RegisterPackage( _commandRouter );

    private void RegisterContentsCommands() => StructureEditor.RegisterContents( _commandRouter );

    private sealed class StructureHost( StudioWindow window ) : FeatureHost( window ), IEpubStructureHost<Window>
    {
        public EpubStructureSession? Files => Window.StructureSession;

        public Window Owner => Window;

        public IEpubStructureDialogs<Window> Dialogs => Window.Dialogs;

        public string ContentsTitle => ControlsText.Contents;

        public string BookTitle => UiText.Book;

        public string? SelectedFile() => Window.SelectedRevisionFile();

        public void SelectDocument( string path ) => Window.ActiveDocument.SelectForRebuild( BookSide.Revision, path );

        public void ShowResource( Book book, DocumentLocation location, BookResource resource, string? replacementUnavailable, bool reveal ) =>
            Window.ShowResource( book, location, resource, replacementUnavailable, reveal );

        public void HideResource() => Window.ClearResourceInspection();

        public Task<string?> PickResourceAsync( string title, string[] patterns ) => Window.PickLiveAsync( title, patterns );

        public Task<ImmutableArray<byte>> ReadResourceAsync( string file ) => Window.Storage.ReadResourceAsync( file, CancellationToken.None );

        public string? Status
        {
            get => Window.GlobalStatus.Text;
            set => Window.GlobalStatus.Text = value;
        }

        public bool IsExpected( Exception failure ) => CommandFailurePolicy.IsExpected( failure );

        public void Report( Exception failure, string operation, string context ) => Window.ShowOperationFailure( failure, operation, context );

        public void FollowUp( string command ) => Window.Activity.Track( Window.RunAfterCurrentCommandAsync( command ) );

        public Task OpenAsync( DocumentLocation location ) => Window.OpenExplorerLocationAsync( location );

        public async Task<Func<Task>?> PrepareCoverAsync( EditingSession session, BookCoverChoice choice )
        {
            if ( !choice.Import )
            {
                return () => session.SetCoverAsync( choice.Path, null );
            }

            var file = await Window.Storage.PickAsync( Window.StorageProvider, EpubStructureText.ImportCoverImage, [ .. ImageAsset.FilePatterns ] );
            if ( file is null )
                return null;
            var asset = await Window.Storage.ReadImageAsync( file, CancellationToken.None );
            return () => session.SetCoverAsync( choice.Path, asset );
        }
    }
}
