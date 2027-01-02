using NativeEditor = AvaloniaEdit.TextEditor;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    /// <summary>
    /// The answers of this window that three or more features ask for (#581). The host of a feature takes them from here
    /// and states only what its own feature needs.
    /// </summary>
    private abstract class FeatureHost( StudioWindow window )
    {
        protected StudioWindow Window { get; } = window;

        public EditingSession Session => Window.Session;

        public WorkspaceState State => Window.State;

        public DocumentViews Views => Window.Views;

        public LinkedEditors Linked => Window.Linked;

        public bool IsCurrent( SourceBuffer buffer, NativeEditor editor ) => Views.IsCurrent( buffer, editor );

        public void RevealCodeCaret( BookSide side, NativeEditor editor ) => Linked.RevealCodeCaret( side, editor );

        public EventWork Events => Window.Events;

        public SourceSelectionState Selections => Window.Selections;

        public SourceContentEdits ContentEdits => Window.ContentEdits;

        public Comparison? Comparison => Window.LiveComparison;

        public bool ComparesDrafts => Window.DraftMonitor?.ComparesDrafts == true;

        public int PageCount => Window.PdfPages.Scan.PageCount;

        public bool Closed => Window._closed;

        public bool Rendering => Window._rendering.Suppressed;

        public SuppressionScope Restoring => Window._restoringLocations;

        public bool Writing => Window.FileWriteInProgress;

        public bool PdfFocused => Window.PdfFocused;

        public bool IsReading( BookSide side ) => Window.Synchronizer.Reading.GetValueOrDefault( side );

        public SyncPanes ActiveSyncPane => Window.ActiveSyncPane;

        public IReadOnlyDictionary<string, List<Control>> Commands => Window.Commands;

        public Button Command( string id, string label, string? icon = null ) => Window.Cmd( id, label, icon );

        public void Track( string id, Control control ) => Window.Track( id, control );

        public string? CommandUnavailable( string id ) => Window.CommandUnavailable( id );

        public bool Available( string command ) => Window.CommandUnavailable( command ) is null;

        public bool CommandRefused( string id ) => Window.CommandRefused( id );

        public bool Refused( string command ) => Window.CommandRefused( command );

        public void StartCommand( string id ) => Window.StartCommand( id );

        public Task WaitForPauseAsync( CancellationToken cancellation ) => Task.Delay( Window.Options.Timing.DraftPreviewMilliseconds, cancellation );

        public Task ExecuteAsync( string id ) => Window.ExecuteAsync( id );

        public Task RunAsync( Func<LatestOperation.Ticket, Task> workflow ) => Window._sourceEdits.RunAsync( workflow );

        public Task RunAtSelectionAsync( string command, Func<IContentEdit, Task> edit ) => Window.ContentEdits.RunAsync( command, edit );

        public Task<T> ShowAsync<T>( DialogView view ) => DialogViewWindow.ShowAsync<T>( Window, view );

        public void Report( string message ) => Window.GlobalStatus.Text = message;

        public string? Failure( Exception exception, string operation, string? context = null ) => Window.OperationFailure( exception, operation, context );

        public void ReportFailure( Exception failure, string operation, string? message ) => Window.ShowOperationFailure( failure, operation, message );

        public void ShowStatus( string message ) => Window.GlobalStatus.Text = message;

        public string? EditingUnavailable() => Window.ContentEditingUnavailable();

        public int SourceOffset( SourceBuffer buffer, DocumentLocation location ) => Window.Linked.ResolveSourceOffset( buffer, location, 0 );

        public void UpdateDocumentStatus() => Window.UpdateDocumentStatus();

        public void UpdateContentCommands() => Window.UpdateContentCommands();

        public void UpdateLayout() => Window.UpdateLayout();

        public void OnDetach( Action cleanup ) => Window.Views.Register( cleanup );

        public void ActivateBookSource( BookSide side, string path ) => Window.ActivateBookSource( side, path );

        public Task OpenAsync( DocumentLocation location ) => Window.OpenExplorerLocationAsync( location );

        public void CaptureReading() => Window.CaptureWorkspaceReading();

        public void CancelChangeNavigation() => Window.CancelChangeNavigation();

        public Task RefreshAfterDraftEditAsync() => Window.RefreshAfterDraftEditAsync();

        public Task RefreshAfterStructureChangeAsync() => Window.RefreshAfterStructureChangeAsync();
    }
}
