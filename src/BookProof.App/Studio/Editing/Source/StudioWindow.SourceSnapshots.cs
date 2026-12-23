using NativeCodeEditor = AvaloniaEdit.TextEditor;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private SelectionHost SourceSelectionHost => field ??= new( this );

    private SourceSelectionState Selections => field ??= new( SourceSelectionHost );

    private SourceContentEdits ContentEdits => field ??= new( SourceSelectionHost, _sourceEdits, _sourceWork );

    private sealed class SelectionHost( StudioWindow window ) : FeatureHost( window ), ISourceSelectionHost, ISourceEditHost, ISourceNavigationHost
    {
        public NativeCodeEditor? FindEditor( SourceBuffer buffer ) => Window.Views.CodeInUse( State, buffer );

        public bool CanEdit => Window.ContentEditingUnavailable() is null;

        public void SetContentSelection( SourceBuffer buffer, SourceStructureResult result ) => Window.SetContentSelection( buffer, result );

        public async Task<( int Line, int Column )?> ChooseLineAsync( string path, int[] lengths, int line, int column )
        {
            var choice = await Window.Dialogs.SourceLineAsync( Window, path, lengths, new( line, column ) );
            return choice is null ? null : ( choice.Line, choice.Column );
        }

        public async Task<NativeCodeEditor?> OpenCodeAsync( DocumentLocation location, Func<bool> current )
        {
            await Window.OpenExplorerLocationAsync( location, current );
            if ( !current() )
                return null;
            if ( !Selections.UsesCode )
            {
                await Window.SetActiveEditorAsync( EditorView.Code );
            }
            return Selections.UsesCode && Session.FindBuffer( location.Side, location.Path ) is { } buffer ? FindEditor( buffer ) : null;
        }

        public void RevealCodeCaret( BookSide side, NativeCodeEditor editor ) => Linked.RevealCodeCaret( side, editor );

        public ImmutableArray<SourceDiagnostic> Findings( SourceBuffer buffer ) => Window.CurrentFindings( buffer );

        public string? NavigationFailure( Exception failure, string message ) => Window.OperationFailure( failure, ShellText.Source, message );

        public void Inspect( BookSide side, string path ) => Window.StructureEditor.InspectResource( new( side, path ) );

        public bool CanApply => Window is { _closed: false, FileWriteInProgress: false };

        public void BeginCodeEdit()
        {
            Window.CancelSynchronization();
            Window.CancelChangeNavigation();
        }

        public NativeCodeEditor EditorFor( SourceBuffer buffer ) => FindEditor( buffer ) ?? throw new KeyNotFoundException( buffer.Path );

        public bool IsCurrent( SourceBuffer buffer, NativeCodeEditor editor ) => Window.Views.IsCurrent( buffer, editor );

        public int Offset( SourceBuffer buffer, DocumentLocation location ) => Window.Linked.ResolveSourceOffset( buffer, location, 0 );
    }
}
