using Avalonia.Headless;
using Xunit;
using NativeCodeEditor = AvaloniaEdit.TextEditor;

namespace Vipl.BookProof.SourceEditing.Tests;

public sealed partial class SourceEditingSuite
{
    // #170, #654. Exercise the line prompt without Studio, including a caret move before the answer arrives.
    [ Theory ]
    [ InlineData( false ) ]
    [ InlineData( true ) ]
    public async Task LineNavigationGuardsTheCapturedCaret( bool moveCaret )
    {
        var session = await CodeSession();
        var buffer = session.Open( BookSide.Revision, Path );
        session.Workspace.ActiveSide = buffer.Side;
        session.Workspace.ActivePath = buffer.Path;
        var ui = HeadlessUnitTestSession.GetOrStartForAssembly( typeof( SourceEditingSuite ).Assembly );
        var token = TestContext.Current.CancellationToken;
        var selected = await ui.Dispatch<SourceSpan?>( async () =>
        {
            var editor = new NativeCodeEditor
            {
                Text = buffer.Draft
            };
            var host = new LineHost( session, editor );
            var context = host.Selections.CaptureCode();
            var navigation = new SourceNavigator( host ).NavigateAsync( context, SourceAction.GoToLine, token );
            if ( moveCaret )
            {
                editor.CaretOffset = 1;
            }
            host.Answer.SetResult( ( 1, 3 ) );
            await navigation;
            if ( moveCaret )
            {
                Assert.Equal( SourceEditingText.SourceOrCaretChangedRetryGoToLineFrom, host.Status );
            }
            return host.Selected;
        },
            token );
        Assert.Equal( moveCaret ? null : new SourceSpan( 2, 0 ), selected );
        Assert.False( buffer.Modified );
    }

    private sealed class LineHost( EditingSession session, NativeCodeEditor view ) : ISourceNavigationHost, ISourceSelectionHost
    {
        public EditingSession Session => session;

        public SourceSelectionState Selections => field ??= new( this );

        public bool CanApply => true;

        public bool PdfFocused => false;

        public TaskCompletionSource<( int Line, int Column )?> Answer { get; } = new( TaskCreationOptions.RunContinuationsAsynchronously );
        public SourceSpan? Selected { get; private set; }
        public string? Status { get; private set; }

        public Task<( int Line, int Column )?> ChooseLineAsync( string path, int[] lengths, int line, int column ) => Answer.Task;

        public void SelectRange( NativeCodeEditor editor, SourceBuffer buffer, SourceSpan range ) => Selected = range;

        public void Report( string message ) => Status = message;

        public NativeCodeEditor EditorFor( SourceBuffer buffer ) => view;

        public bool IsCurrent( SourceBuffer buffer, NativeCodeEditor editor ) => ReferenceEquals( editor, view );

        public void BeginCodeEdit()
        {
        }

        public Task<NativeCodeEditor?> OpenCodeAsync( DocumentLocation location ) => throw new InvalidOperationException();

        public void Inspect( BookSide side, string path ) => throw new InvalidOperationException();

        public int Offset( SourceBuffer buffer, DocumentLocation location ) => throw new InvalidOperationException();
    }
}
