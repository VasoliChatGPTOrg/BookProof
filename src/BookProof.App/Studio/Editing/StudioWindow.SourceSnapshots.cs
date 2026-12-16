using NativeCodeEditor = AvaloniaEdit.TextEditor;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private SelectionHost SourceSelectionHost => field ??= new( this );
    private SourceSelectionState Selections => field ??= new( SourceSelectionHost );
    private SourceContentEdits ContentEdits => field ??= new( SourceSelectionHost, _sourceEdits, _sourceWork );

    private sealed class SelectionHost( StudioWindow window ) : ISourceSelectionHost, ISourceEditHost
    {
        public SourceSelectionState Selections => window.Selections;
        public bool CanEdit => window.ContentEditingUnavailable() is null;
        public bool CommandRefused( string command ) => window.CommandRefused( command );
        public void SetContentSelection( SourceBuffer buffer, SourceStructureResult result ) => window.SetContentSelection( buffer, result );
        public Task RefreshAfterDraftEditAsync() => window.RefreshAfterDraftEditAsync();
        public void Report( string message ) => window.GlobalStatus.Text = message;
        public void UpdateDocumentStatus() => window.UpdateDocumentStatus();

        public EditingSession Session => window.Session;
        public bool CanApply => !window._closed && !window.FileWriteInProgress;
        public bool PdfFocused => window.PdfFocused;

        public void BeginCodeEdit()
        {
            window.CancelSynchronization();
            window.CancelChangeNavigation();
        }

        public NativeCodeEditor EditorFor( SourceBuffer buffer ) => window.Views[ buffer.Side ].Editors[ buffer.Path ];
        public bool IsCurrent( SourceBuffer buffer, NativeCodeEditor editor ) => window.Views.IsCurrent( buffer, editor );
        public int Offset( SourceBuffer buffer, DocumentLocation location ) => window.Linked.ResolveSourceOffset( buffer, location, 0 );
    }
}
