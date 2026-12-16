using NativeCodeEditor = AvaloniaEdit.TextEditor;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private SourceSelectionState Selections => field ??= new( new SelectionHost( this ) );

    private sealed class SelectionHost( StudioWindow window ) : ISourceSelectionHost
    {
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
