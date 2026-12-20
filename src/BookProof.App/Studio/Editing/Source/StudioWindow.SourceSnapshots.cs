using NativeCodeEditor = AvaloniaEdit.TextEditor;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private SelectionHost SourceSelectionHost => field ??= new( this );

    private SourceSelectionState Selections => field ??= new( SourceSelectionHost );

    private SourceContentEdits ContentEdits => field ??= new( SourceSelectionHost, _sourceEdits, _sourceWork );

    private sealed class SelectionHost( StudioWindow window ) : ISourceSelectionHost, ISourceEditHost, ISourceNavigationHost
    {
        public SourceSelectionState Selections => window.Selections;

        public NativeCodeEditor? FindEditor( SourceBuffer buffer ) => window.Views[ buffer.Side ].Editors.GetValueOrDefault( buffer.Path );

        public bool CanEdit => window.ContentEditingUnavailable() is null;

        public bool CommandRefused( string command ) => window.CommandRefused( command );

        public void SetContentSelection( SourceBuffer buffer, SourceStructureResult result ) => window.SetContentSelection( buffer, result );

        public Task RefreshAfterDraftEditAsync() => window.RefreshAfterDraftEditAsync();

        public void Report( string message ) => window.GlobalStatus.Text = message;

        public async Task<( int Line, int Column )?> ChooseLineAsync( string path, int[] lengths, int line, int column )
        {
            var choice = await window.Dialogs.SourceLineAsync( window, path, lengths, new( line, column ) );
            return choice is null ? null : ( choice.Line, choice.Column );
        }

        public async Task<NativeCodeEditor?> OpenCodeAsync( DocumentLocation location )
        {
            await window.OpenExplorerLocationAsync( location );
            return window.Views[ location.Side ].Editors.GetValueOrDefault( location.Path );
        }

        public void Inspect( BookSide side, string path ) => window.ShowResourceInspection( new( side, path ) );

        public void SelectRange( NativeCodeEditor editor, SourceBuffer buffer, SourceSpan range ) => window.SelectSourceRange( editor, buffer, range );

        public void UpdateDocumentStatus() => window.UpdateDocumentStatus();

        public EditingSession Session => window.Session;

        public bool CanApply => window is { _closed: false, FileWriteInProgress: false };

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
