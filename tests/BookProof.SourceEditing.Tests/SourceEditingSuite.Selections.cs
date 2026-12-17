using NativeCodeEditor = AvaloniaEdit.TextEditor;
using Xunit;

namespace Vipl.BookProof.SourceEditing.Tests;

public sealed partial class SourceEditingSuite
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

    // #654. A viewport update while a dialog has focus must not steal a backwards Design selection.
    [ Fact( DisplayName = "Design keeps the selected range after a position update and refuses a stale command" ) ]
    public async Task KeepsDesignRange()
    {
        var session = await CodeSession();
        var buffer = session.Open( BookSide.Revision, Path );
        var state = session.Workspace;
        state.ActiveSide = buffer.Side;
        state.ActivePath = Path;
        state.Editor = EditorView.Design;
        var view = state.ViewFor( buffer.Side, Path );
        var start = buffer.Draft.IndexOf( "After", StringComparison.Ordinal );
        Assert.True( start >= 0 );
        var first = new DocumentLocation( buffer.Side, Path, TextOffset: start );
        var last = first with
        {
            TextOffset = start + 5
        };
        view.Selection = new( last, first );
        var host = new SelectionHost( session );
        var selections = new SourceSelectionState( host );
        var target = selections.Capture();
        Assert.True( target.Range == new SourceSelection( start + 5, start ) );
        view.Position = last;
        Assert.True( selections.IsCurrent( target ) );
        host.PdfFocused = true;
        Assert.True( !selections.IsCurrent( target ) );
        host.PdfFocused = false;
        host.CanApply = false;
        Assert.True( !selections.IsCurrent( target ) );
        host.CanApply = true;
        view.Selection = new( first, last );
        Assert.True( !selections.IsCurrent( target ) );
        view.Selection = target.Design;
        Assert.True( selections.IsCurrent( target ) );
        session.UpdateDraft( buffer, buffer.Draft.Replace( "After", "Changed", StringComparison.Ordinal ) );
        Assert.True( !selections.IsCurrent( target ) );
    }

    // #654. Code and command snapshots must reconstruct the same anchor on either side of the caret.
    [ Fact( DisplayName = "Code keeps the direction of a selection and the location of an empty caret" ) ]
    public void KeepsCodeDirection()
    {
        Assert.True( SourceSelection.FromOffsets( 8, 3, 5 ) == new SourceSelection( 3, 8 ) );
        Assert.True( SourceSelection.FromOffsets( 3, 3, 5 ) == new SourceSelection( 8, 3 ) );
        // #581, #578. Both ends of a secondary editor's selection follow a shorter shared draft.
        Assert.True( new SourceSelection( 8, 3 ).Clamp( 5 ) == new SourceSelection( 5, 3 ) );
        Assert.True( new SourceSelection( 3, 8 ).Clamp( 5 ) == new SourceSelection( 3, 5 ) );
        Assert.True( new SourceSelection( 8, 3 ).Clamp( 0 ) == default );
        Assert.True( SourceSelection.FromOffsets( 6, 0, 0 ) == new SourceSelection( 6, 6 ) );
    }
}
