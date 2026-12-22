using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Vipl.BookProof.BookModel;
using Vipl.BookProof.Core;
using Vipl.BookProof.Findings;
using Vipl.BookProof.Modules;
using Vipl.BookProof.Preferences;
using Vipl.BookProof.Proofing.Localization;
using Vipl.BookProof.TestFixtures;
using Vipl.BookProof.UI.Dialogs;
using Vipl.BookProof.UI.Localization;
using Vipl.BookProof.UI.Themes;
using Xunit;

namespace Vipl.BookProof.Proofing.Tests;

public sealed partial class ProofingSuite
{
    private const string Second = "second.xhtml";

    // #306 (759d4b570) and #581. The cleanup keeps what the user left out, commits the files of its scope in one Undo step and refuses
    // an answer when the book changed while the list was open.
    [ AvaloniaFact( DisplayName = "Ligature cleanup commits the chosen occurrences once and refuses an answer for a changed book" ) ]
    public async Task CleansUpLigatures()
    {
        var session = await RevisionSession( ( Chapter, "<p>ﬀ and ﬁ</p>" ), ( Second, "<p>Oﬃce</p>" ) );
        var ( first, second ) = Sources();
        ReviewHost host = new( session, null );

        await Clean( null );
        Assert.Empty( host.Log );
        await Clean( _ => session.Touch() );
        Assert.Equal( [ ControlsText.TypographyContextChanged ], host.Log );
        Assert.False( session.CanUndo );

        host.Log.Clear();
        await Clean( choices => choices.SelectedItems!.RemoveAt( 0 ) );
        Assert.Equal( [ "refreshed", ControlsText.Format( ControlsText.TypographyApplied, 2 ) ], host.Log );
        Assert.Equal( ( first.Replace( "ﬁ", "fi", StringComparison.Ordinal ), second.Replace( "ﬃ", "ffi", StringComparison.Ordinal ) ), Sources() );
        await session.UndoAsync( ct: TestContext.Current.CancellationToken );
        Assert.Equal( ( first, second ), Sources() );
        return;

        Task Clean( Action<ListBox>? edit ) => host.RunAsync( host.Review.CleanUpLigaturesAsync, view => edit is null ? null : Confirm( view, edit ) );

        ( string First, string Second ) Sources() =>
            ( session.Project.After!.GetDocumentSource( Chapter ), session.Project.After!.GetDocumentSource( Second ) );
    }

    // #288 (2482df4b5) and #581. OCR findings are candidates only: the review opens a chosen place and never edits the book.
    [ AvaloniaFact( DisplayName = "The OCR review opens the chosen candidate only while the checked book is current" ) ]
    public async Task OpensOcrCandidates()
    {
        var session = await RevisionSession( ( Chapter, "<p>Nothing to report</p>" ), ( Second, "<p>An exam-\nple of a split word.</p>" ) );
        var version = session.ChangeVersion;
        ReviewHost host = new( session, null );

        await host.RunAsync( host.Review.ReviewOcrAsync, view => Confirm( view ) );
        var offset = session.Project.After!.GetDocumentSource( Second ).IndexOf( '-', StringComparison.Ordinal );
        Assert.Equal( [ Second + ":" + offset ], host.Log );
        Assert.True( session.ChangeVersion == version && !session.CanUndo );

        host.Log.Clear();
        await host.RunAsync( host.Review.ReviewOcrAsync, view => Confirm( view, _ => session.Touch() ) );
        Assert.Empty( host.Log );
    }

    // #464, #602 and #581. Corrections start only from the editable revision. A confirmed one is a single Undo step, and the recount keeps
    // the accepted finding listed beside the ones still open.
    [ AvaloniaFact( DisplayName = "A confirmed correction commits once and recounts its file, but not from a read-only pane" ) ]
    public async Task CorrectsFindings()
    {
        var session = await RevisionSession( ( Chapter, "<p><em>ﬀ</em> and ﬃ</p>" ) );
        var source = session.Project.After!.GetDocumentSource( Chapter );
        using var view = new SessionScope<EditingSession>( Factory, session );
        ReviewHost host = new( session, view.Find<ProofingSession>() );
        var review = host.Review;

        await host.RunAsync( work => review.CheckAsync( "proof-typography", work ), _ => null );
        Assert.True( review.Rows.Unresolved is [ { Suggestion.After: "ff" }, { Suggestion.After: "ffi" } ] );
        Assert.Equal( ProofingText.SelectProofingIssueFirst, review.Refusal( FindingAction.Correct ) );
        review.Select( review.Rows.Unresolved[ 0 ] );
        Assert.Null( review.Refusal( FindingAction.Correct ) );

        host.Target = new( BookSide.Original, false );
        Assert.Equal( ProofingText.ProofingReadOnlyPane, review.Refusal( FindingAction.Ignore ) );
        await Replace();
        Assert.Equal( [ ProofingText.ProofingQueueRequiresCheck ], host.Log );
        Assert.False( session.CanUndo );

        host.Log.Clear();
        host.Target = new( BookSide.Revision, false );
        await Replace();
        Assert.Equal( [ "refreshed", ControlsText.Format( ProofingText.ProofingReplacementsApplied, 1 ) ], host.Log );
        Assert.Equal( source.Replace( "ﬀ", "ff", StringComparison.Ordinal ), session.Project.After!.GetDocumentSource( Chapter ) );
        Assert.True( review.Rows.Rows.Length == 2 && review.Rows.Unresolved is [ { Suggestion.After: "ffi" } ] );
        await CheckOnlyEditUndoneAsync( session, Chapter, source, TestContext.Current.CancellationToken );
        return;

        Task Replace() => host.RunAsync( review.Replacements.ReplaceAsync, _ => ConfirmationChoice.Discard );
    }

    /// <summary>Changes the list of a dialog, presses its action and returns what the dialog closes with.</summary>
    private static object? Confirm( DialogView view, Action<ListBox>? edit = null )
    {
        object? result = null;
        view.CloseRequested += closed => result = closed;
        edit?.Invoke( view.GetLogicalDescendants().OfType<ListBox>().Single() );
        view.GetLogicalDescendants().OfType<Button>().Single( button => button.IsDefault ).RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
        return result;
    }

    // #581. The review asks the window for the active pane, its texts and dialogs. The log keeps what it would show.
    private sealed class ReviewHost : IProofingReviewHost, IWorkspacePreferences
    {
        private readonly EditingSession _session;
        private Func<DialogView, object?> _answer = _ => null;

        public ReviewHost( EditingSession session, ProofingSession? participant )
        {
            // The lists take their height from the shared layout.
            Application.Current!.Styles.Add( new StudioMetrics() );
            _session = session;
            Participant = participant;
            Review = new( this, new(), new(), new( this ) );
        }

        public ProofingReview Review { get; }

        public List<string> Log { get; } = [];

        public EditingSession Current => _session;

        public ProofingSession? Participant { get; }

        public string? WorkspaceId => null;

        public FindingTarget Target { get; set; } = new( BookSide.Revision, false );

        public async Task RunAsync( Func<LatestOperation.Ticket, Task> action, Func<DialogView, object?> answer )
        {
            _answer = answer;
            using LatestOperation work = new();
            await work.RunAsync( action );
        }

        public Task<T> ShowAsync<T>( DialogView dialog ) => Task.FromResult( _answer( dialog ) is T result ? result : default! );

        public ( string Path, string Text )[] ReadRevision( Book book, string? path = null ) =>
            [ .. book.Documents.Where( document => path is null || document.Path == path ).Select( document => ( document.Path, book.GetDocumentSource( document.Path ) ) ) ];

        public Task RevealAsync( DocumentLocation location )
        {
            Log.Add( location.Path + ":" + location.SourceOffset );
            return Task.CompletedTask;
        }

        public Task RefreshAfterDraftEditAsync()
        {
            Log.Add( "refreshed" );
            return Task.CompletedTask;
        }

        public void Report( string message ) => Log.Add( message );

        public bool Refused( string command ) => false;

        public bool Known( ProofingDiagnostic finding ) => false;

        public string? EditingUnavailable() => null;

        public void Refresh()
        {
        }

        public ProofingRange CaptureSelection() => throw new InvalidOperationException();

        public Task RevealAsync( ProofingQueue queue, ProofingDiagnostic finding ) => throw new InvalidOperationException();

        public string SettingsPath => "settings.json";
    }
}
