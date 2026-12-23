namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private StructureHost StructureWork => field ??= new( this );

    private EpubStructureEditor<Window> StructureEditor => field ??= new( StructureWork, new PackageCommands( () => Session, UiText.Lookup ) );

    private StructurePanel BookNodes => field ??= _owned.Add( new StructurePanel( StructureWork, StructureEditor, _names ) );

    private void RegisterMetadataCommands() => StructureEditor.RegisterPackage( _commandRouter );

    private void RegisterContentsCommands()
    {
        StructureEditor.RegisterContents( _commandRouter, () => FocusToolAsync( EpubStructureModule.StructurePane ) );
        SessionViews.Add( ResetBookNodes );
    }

    private void ResetBookNodes() => BookNodes.Reset();

    private sealed class StructureHost( StudioWindow window ) : FeatureHost( window ), IEpubStructureHost<Window>, IStructurePaneHost
    {
        /// <summary>The caret is known in a readable document only. Of any other text the pane follows the file.</summary>
        public StructurePlace? Caret
        {
            get
            {
                if ( Session.ActiveBuffer is not { Side: BookSide.Revision } buffer )
                    return null;
                return new( buffer.Path, buffer.Draft, ContentEdits.Unavailable( false, UiText.Lookup ) is null ? Selections.Peek().Range.Active : 0 );
            }
        }

        public EpubStructureSession? Files => Window.StructureSession;

        public Window Owner => Window;

        public IEpubStructureDialogs<Window> Dialogs => Window.Dialogs;

        public string BookTitle => UiText.Book;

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
