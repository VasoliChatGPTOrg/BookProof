using System.Collections.Immutable;
using Vipl.BookProof.Modules;
using Vipl.BookProof.UI.Localization;
using Xunit;
using NativeCodeEditor = AvaloniaEdit.TextEditor;

namespace Vipl.BookProof.SourceEditing.Tests;

public sealed partial class SourceEditingSuite
{
    // #170, #654. Exercise the line prompt without Studio, including a caret move before the answer arrives.
    [ Theory ]
    [ InlineData( false ) ]
    [ InlineData( true ) ]
    public Task LineNavigationGuardsTheCapturedCaret( bool moveCaret ) => InterfaceAsync( async () =>
    {
        using var host = await NavigationHost.OpenAsync();
        var navigation = host.Navigator.NavigateAsync( SourceAction.GoToLine );
        if ( moveCaret )
        {
            host.Editor.CaretOffset = 1;
        }
        host.Answer.SetResult( ( 1, 3 ) );
        await navigation;
        Assert.Equal( moveCaret ? [ SourceEditingText.SourceOrCaretChangedRetryGoToLineFrom ] :
            [ "reveal 2..2", ControlsText.Format( SourceEditingText.SourcePositionStatus, BookSide.Revision, Path, 1, 3 ) ], host.Shown() );
        Assert.False( host.Buffer.Modified );
    } );

    // #409 (ca2f3930b) and #581. A finding belongs to the exact draft it describes. One of another draft, a draft that changes while
    // its document opens and a workspace that writes a file leave the selection alone.
    [ Fact( DisplayName = "A listed finding selects its range only in the draft it describes" ) ]
    public Task OpensCurrentFindings() => InterfaceAsync( async () =>
    {
        using var host = await NavigationHost.OpenAsync();
        var offset = host.Buffer.Draft.IndexOf( "After", StringComparison.Ordinal );
        SourceDiagnostic finding = new( offset, 5, 1, offset + 1, "test", "After" );
        SourceDiagnosticRow row = new( host.Buffer, host.Buffer.Draft, finding, false );
        await host.Navigator.OpenAsync( row );
        Assert.Equal( [ SourceEditingText.SourceDiagnosticIsStaleSelectTheCurrentError ], host.Shown() );
        host.Listed = [ finding ];
        await host.Navigator.OpenAsync( row );
        Assert.Equal( [ $"open {offset}",
            $"reveal {offset}..{offset + 5}",
            ControlsText.Format( SourceEditingText.SourceError, BookSide.Revision, Path, finding.Line, finding.Column ) ],
            host.Shown() );
        Assert.Equal( "After", host.Editor.SelectedText );

        host.Opening = () => throw new IOException( "unreadable" );
        await host.Navigator.OpenAsync( row );
        Assert.Equal( [ $"open {offset}", ControlsText.Format( SourceEditingText.CouldNotOpenSourceDiagnosticMessage, "unreadable" ) ], host.Shown() );

        host.CanApply = false;
        await host.Navigator.OpenAsync( row );
        Assert.Empty( host.Shown() );
        host.CanApply = true;
        host.Editor.Select( 0, 0 );
        host.Opening = () => host.Session.UpdateDraft( host.Buffer, host.Buffer.Draft + " " );
        await host.Navigator.OpenAsync( row );
        Assert.Equal( [ $"open {offset}" ], host.Shown() );
        Assert.Equal( 0, host.Editor.SelectionLength );
    } );

    // #438 and #464 (annotations), #467 (citations), #468 (accessibility findings) and #581. The tools of other modules open their
    // ranges through one flow. It tells them whether the range is selected: not after the draft or the request changed, and not
    // without an exact place.
    [ Fact( DisplayName = "Revealing a source range selects it while its draft and the request are current" ) ]
    public Task RevealsCurrentRanges() => InterfaceAsync( async () =>
    {
        using var host = await NavigationHost.OpenAsync();
        var draft = host.Buffer.Draft;
        DocumentLocation place = new( BookSide.Revision, Path )
        {
            SourceOffset = draft.IndexOf( "After", StringComparison.Ordinal )
        };
        Assert.True( await host.Navigator.RevealAsync( place, 5, () => true ) );
        Assert.Equal( ( "After", place.SourceOffset + 5 ), ( host.Editor.SelectedText, host.Editor.CaretOffset ) );
        Assert.True( await host.Navigator.RevealAsync( place, draft.Length, () => true ) );
        Assert.Equal( draft[ place.SourceOffset.Value .. ], host.Editor.SelectedText );
        host.Editor.Select( 0, 0 );
        Assert.False( await host.Navigator.RevealAsync( place with
        {
            SourceOffset = null
        }, 5, () => true ) );

        var current = true;
        host.Opening = () => current = false;
        Assert.False( await host.Navigator.RevealAsync( place, 5, () => current ) );
        host.Opening = () => host.Session.UpdateDraft( host.Buffer, draft + " " );
        Assert.False( await host.Navigator.RevealAsync( place, 5, () => true ) );
        Assert.Equal( 0, host.Editor.SelectionLength );
    } );

    /// <summary>One open chapter in Code. The check decides what happens while a document opens.</summary>
    private sealed class NavigationHost : ISourceNavigationHost, ISourceSelectionHost, IDisposable
    {
        private readonly LatestOperation _work = new();
        private readonly List<string> _log = [];

        private NavigationHost( EditingSession session )
        {
            Session = session;
            Buffer = session.Open( BookSide.Revision, Path );
            session.Workspace.ActiveSide = Buffer.Side;
            session.Workspace.ActivePath = Buffer.Path;
            Editor = new()
            {
                Text = Buffer.Draft
            };
        }

        public static async Task<NavigationHost> OpenAsync() => new( await CodeSession() );

        public EditingSession Session { get; }

        public SourceBuffer Buffer { get; }

        public NativeCodeEditor Editor { get; }

        public SourceNavigator Navigator => field ??= new( this, _work );

        public SourceSelectionState Selections => field ??= new( this );

        public bool CanApply { get; set; } = true;

        public bool PdfFocused => false;

        public TaskCompletionSource<( int Line, int Column )?> Answer { get; } = new( TaskCreationOptions.RunContinuationsAsynchronously );

        public ImmutableArray<SourceDiagnostic> Listed { get; set; } = [];

        public Action Opening { get; set; } = () =>
        {
        };

        /// <summary>What the navigation opened, revealed and reported since the last call.</summary>
        public string[] Shown() => TakeShown( _log );

        public Task<( int Line, int Column )?> ChooseLineAsync( string path, int[] lengths, int line, int column ) => Answer.Task;

        public Task<NativeCodeEditor?> OpenCodeAsync( DocumentLocation location, Func<bool> current )
        {
            _log.Add( $"open {location.SourceOffset}" );
            Opening();
            return Task.FromResult( current() ? Editor : null );
        }

        public void RevealCodeCaret( BookSide side, NativeCodeEditor editor ) =>
            _log.Add( $"reveal {editor.SelectionStart}..{editor.SelectionStart + editor.SelectionLength}" );

        public ImmutableArray<SourceDiagnostic> Findings( SourceBuffer buffer ) => Listed;

        public void Report( string message ) => _log.Add( message );

        public string NavigationFailure( Exception failure, string message ) => ControlsText.Format( message, failure.Message );

        public NativeCodeEditor EditorFor( SourceBuffer buffer ) => Editor;

        public bool IsCurrent( SourceBuffer buffer, NativeCodeEditor editor ) => ReferenceEquals( editor, Editor );

        public void BeginCodeEdit()
        {
        }

        public void Inspect( BookSide side, string path ) => throw new InvalidOperationException();

        public int Offset( SourceBuffer buffer, DocumentLocation location ) => throw new InvalidOperationException();

        public void Dispose() => _work.Dispose();
    }
}
