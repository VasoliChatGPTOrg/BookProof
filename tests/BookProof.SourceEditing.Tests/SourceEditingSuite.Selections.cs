using Vipl.BookProof.Modules;
using Xunit;
using NativeCodeEditor = AvaloniaEdit.TextEditor;

namespace Vipl.BookProof.SourceEditing.Tests;

public sealed partial class SourceEditingSuite
{
    // #654. Paste and removal capture a Design position against the same revision buffer.
    private static async Task<( EditingSession Session, SourceBuffer Buffer, DocumentViewState View )> DesignSelectionAsync()
    {
        var session = await CodeSession();
        var buffer = session.Open( BookSide.Revision, Path );
        session.Workspace.Editor = EditorView.Design;
        var view = session.Workspace.ViewFor( buffer.Side, Path );
        view.Position = new( buffer.Side, Path, TextOffset: 1 );
        return ( session, buffer, view );
    }

    // #654 and #581. The window owns controls, so this host rejects any attempt to use a Code editor in Design.
    private sealed class SelectionHost( EditingSession session, List<string>? log = null ) : ISourceSelectionHost, ISourceEditHost, IDisposable
    {
        private readonly SourceCommandWorkflows _commands = new();
        private readonly LatestOperation _transforms = new();

        public SourceContentEdits Edits => field ??= new( this, _commands, _transforms );

        public void Dispose()
        {
            _transforms.Dispose();
            _commands.Dispose();
        }

        public EditingSession Session { get; } = session;
        public bool CanApply { get; set; } = true;
        public bool PdfFocused { get; set; }

        public SourceSelectionState Selections => field ??= new( this );

        public bool CanEdit => CanApply;

        public string? Status { get; private set; }
        public int Refreshes { get; private set; }

        public bool CommandRefused( string command ) => false;

        public NativeCodeEditor? FindEditor( SourceBuffer buffer ) => null;

        public void SetContentSelection( SourceBuffer buffer, SourceStructureResult result ) =>
            Selections.SetResult( buffer, result, ( source, offset ) => new( source.Side, source.Path )
            {
                SourceOffset = offset,
                BlockIndex = 0
            } );

        public Task RefreshAfterDraftEditAsync()
        {
            Refreshes ++;
            return Task.CompletedTask;
        }

        public void Report( string message )
        {
            Status = message;
            log?.Add( message );
        }

        public void UpdateDocumentStatus() => throw new InvalidOperationException();

        public void BeginCodeEdit() => throw new InvalidOperationException();

        public NativeCodeEditor EditorFor( SourceBuffer buffer ) => throw new InvalidOperationException();

        public bool IsCurrent( SourceBuffer buffer, NativeCodeEditor editor ) => throw new InvalidOperationException();

        public int Offset( SourceBuffer buffer, DocumentLocation location ) => location.SourceOffset ?? location.TextOffset;
    }

    // #654 and #643. A committed revision has a new book instance but keeps its open buffer and selection direction.
    [ Fact ]
    public async Task RestoresCommittedSelectionOnlyInOriginalBuffer()
    {
        var ( session, buffer, view ) = await DesignSelectionAsync();
        var start = buffer.Draft.IndexOf( "After", StringComparison.Ordinal );
        view.Position = new( buffer.Side, Path )
        {
            SourceOffset = start
        };
        using var host = new SelectionHost( session );
        var edits = host.Edits;
        var input = host.Selections.Capture();
        var result = await session.EditSelectedXhtmlAsync( buffer,
            ( source, _, _ ) => new( source.Replace( "After", "Edited", StringComparison.Ordinal ), start + 6, start ), CancellationToken.None );
        await edits.ShowTransactionAsync( input, result, "saved" );
        Assert.Equal( start + 6, view.Selection?.Anchor.SourceOffset );
        Assert.Equal( start, view.Position?.SourceOffset );
        Assert.Equal( start, view.SelectionStart );
        Assert.Equal( start + 6, view.SelectionEnd );
        Assert.Equal( 1, host.Refreshes );
        session.SetBook( buffer.Side, await ChapterBook( ( Path, "<p>Replacement</p>" ) ) );
        session.Open( buffer.Side, Path );
        await edits.ShowTransactionAsync( input, result, "late" );
        Assert.Equal( "saved", host.Status );
        Assert.Equal( 1, host.Refreshes );
    }

    // #654. A confirmation belongs to the selection that opened it, even when the same document stays active.
    [ Fact ]
    public async Task RejectsRemovalAfterSelectionMoves()
    {
        var ( session, buffer, view ) = await DesignSelectionAsync();
        using var host = new SelectionHost( session );
        var edits = host.Edits;
        Assert.Null( edits.Unavailable( true, key => key ) );
        List<string> prompts = [];
        await edits.RemoveAsync( "delete",
            "confirm",
            "stale",
            "done",
            ( _, _, _, _ ) => throw new InvalidOperationException(),
            null,
            detail =>
        {
            prompts.Add( detail );
            view.Position = new( buffer.Side, Path, TextOffset: 2 );
            return Task.FromResult( true );
        } );
        Assert.Equal( "confirm", Assert.Single( prompts ) );
        Assert.Equal( "stale", host.Status );
        Assert.Equal( 0, host.Refreshes );
        session.Workspace.Editor = EditorView.Code;
        Assert.Equal( "SelectWritableRevisionXHTMLInCodeOrSplitFirst", edits.Unavailable( true, key => key ) );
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
        using var host = new SelectionHost( session );
        var selections = new SourceSelectionState( host );
        var target = selections.Capture();
        Assert.True( target.Range == new SourceSelection( start + 5, start ) );
        view.Position = last;
        Assert.True( selections.IsCurrent( target ) );
        host.PdfFocused = true;
        Assert.False( selections.IsCurrent( target ) );
        host.PdfFocused = false;
        host.CanApply = false;
        Assert.False( selections.IsCurrent( target ) );
        host.CanApply = true;
        view.Selection = new( first, last );
        Assert.False( selections.IsCurrent( target ) );
        view.Selection = target.Design;
        Assert.True( selections.IsCurrent( target ) );
        session.UpdateDraft( buffer, buffer.Draft.Replace( "After", "Changed", StringComparison.Ordinal ) );
        Assert.False( selections.IsCurrent( target ) );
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
