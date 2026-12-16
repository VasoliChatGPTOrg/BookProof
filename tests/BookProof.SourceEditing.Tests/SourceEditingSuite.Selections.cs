using NativeCodeEditor = AvaloniaEdit.TextEditor;

namespace Vipl.BookProof.SourceEditing.Tests;

internal sealed partial class SourceEditingSuite
{
    // #654 and #581. The window owns controls, so this host rejects any attempt to use a Code editor in Design.
    private sealed class SelectionHost( EditingSession session ) : ISourceSelectionHost
    {
        public EditingSession Session { get; } = session;
        public bool CanApply { get; set; } = true;
        public bool PdfFocused { get; set; }

        public void BeginCodeEdit() => throw new InvalidOperationException();

        public NativeCodeEditor EditorFor( SourceBuffer buffer ) => throw new InvalidOperationException();

        public bool IsCurrent( SourceBuffer buffer, NativeCodeEditor editor ) => throw new InvalidOperationException();

        public int Offset( SourceBuffer buffer, DocumentLocation location ) => location.SourceOffset ?? location.TextOffset;
    }

    private async Task SourceSelectionChecks()
    {
        // #654. A viewport update while a dialog has focus must not steal a backwards Design selection.
        await Test( "Design keeps the selected range after a position update and refuses a stale command",
            async () =>
            {
                var session = await CodeSession();
                var buffer = session.Open( BookSide.Revision, Path );
                var state = session.Workspace;
                state.ActiveSide = buffer.Side;
                state.ActivePath = Path;
                state.Editor = EditorView.Design;
                var view = state.ViewFor( buffer.Side, Path );
                var start = buffer.Draft.IndexOf( "After", StringComparison.Ordinal );
                Check( start >= 0 );
                var first = new DocumentLocation( buffer.Side, Path, TextOffset: start );
                var last = first with
                {
                    TextOffset = start + 5
                };
                view.Selection = new( last, first );
                var host = new SelectionHost( session );
                var selections = new SourceSelectionState( host );
                var target = selections.Capture();
                Check( target.Range == new SourceSelection( start + 5, start ) );
                view.Position = last;
                Check( selections.IsCurrent( target ) );
                host.PdfFocused = true;
                Check( !selections.IsCurrent( target ) );
                host.PdfFocused = false;
                host.CanApply = false;
                Check( !selections.IsCurrent( target ) );
                host.CanApply = true;
                view.Selection = new( first, last );
                Check( !selections.IsCurrent( target ) );
                view.Selection = target.Design;
                Check( selections.IsCurrent( target ) );
                session.UpdateDraft( buffer, buffer.Draft.Replace( "After", "Changed", StringComparison.Ordinal ) );
                Check( !selections.IsCurrent( target ) );
            } );

        // #654. Code and command snapshots must reconstruct the same anchor on either side of the caret.
        await Test( "Code keeps the direction of a selection and the location of an empty caret",
            () =>
            {
                Check( SourceSelection.FromOffsets( 8, 3, 5 ) == new SourceSelection( 3, 8 ) );
                Check( SourceSelection.FromOffsets( 3, 3, 5 ) == new SourceSelection( 8, 3 ) );
                // #581, #578. Both ends of a secondary editor's selection follow a shorter shared draft.
                Check( new SourceSelection( 8, 3 ).Clamp( 5 ) == new SourceSelection( 5, 3 ) );
                Check( new SourceSelection( 3, 8 ).Clamp( 5 ) == new SourceSelection( 3, 5 ) );
                Check( new SourceSelection( 8, 3 ).Clamp( 0 ) == default );
                Check( SourceSelection.FromOffsets( 6, 0, 0 ) == new SourceSelection( 6, 6 ) );
                return Task.CompletedTask;
            } );
    }
}
