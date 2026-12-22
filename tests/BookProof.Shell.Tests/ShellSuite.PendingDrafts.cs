using Avalonia.Headless.XUnit;
using Vipl.BookProof.Core;
using Vipl.BookProof.Shell.Dialogs;
using Vipl.BookProof.Shell.Localization;
using Vipl.BookProof.UI.Dialogs;
using Xunit;

namespace Vipl.BookProof.Shell.Tests;

public sealed partial class ShellSuite
{
    // 521fb9467 and #581. The list applies every draft or opens the chosen one. Cancel changes nothing, and an answer given for
    // older drafts, or for a command that is refused by then, applies nothing.
    [ Fact( DisplayName = "The list of pending drafts opens one or applies all and refuses an answer for older drafts" ) ]
    public async Task ReviewsPendingDrafts()
    {
        var session = new EditingSession();
        var ( draft, pending ) = await AddPendingDraftAsync( session );
        DraftHost host = new( session );
        PendingDraftActions actions = new( host );
        await Review( null );
        await Review( new( PendingDraftAction.Open, draft.Path ), "open " + draft.Path );
        host.WhileShown = () => session.UpdateDraft( draft, pending + "\n" );
        await Review( new( PendingDraftAction.ApplyAll ), ShellText.PendingDraftListChanged );
        host.WhileShown = () => host.Refused = DraftCommands.Apply;
        await Review( new( PendingDraftAction.ApplyAll ) );
        Assert.True( draft.Modified && session.HistoryCount == 0 );
        host.Refused = null;
        host.WhileShown = null;
        await Review( new( PendingDraftAction.ApplyAll ), "refresh book" );
        Assert.True( !draft.Modified && session.HistoryCount == 1 );
        host.Refused = DraftCommands.Pending;
        host.WhileShown = () => throw new InvalidOperationException( "The list was shown" );
        await Review( null );
        return;

        async Task Review( PendingDraftChoice? answer, params string[] shown )
        {
            host.Answer = answer;
            await actions.ReviewAsync();
            Assert.Equal( shown, host.Shown() );
        }
    }

    // #278 (b9043bbc0) and #581. Drafts that are not chosen stay pending, and the list is refused once its selection is gone.
    [ AvaloniaFact( DisplayName = "Applying the chosen drafts leaves the others pending and refuses a list that changed" ) ]
    public async Task AppliesChosenDrafts()
    {
        var session = new EditingSession();
        session.SetBook( BookSide.Revision, await ChapterBook( ( "first.xhtml", "<p>One</p>" ), ( "last.xhtml", "<p>Two</p>" ) ) );
        var ( first, last ) = ( Edit( "first.xhtml" ), Edit( "last.xhtml" ) );
        DraftHost host = new( session );
        PendingDraftActions actions = new( host );
        await Apply( null, true );
        await Apply( [], true );
        await Apply( [ last.Path ], false, ShellText.PendingDraftListChanged );
        host.WhileShown = () => host.Refused = DraftCommands.Selected;
        await Apply( [ last.Path ], true, ShellText.PendingDraftListChanged );
        Assert.True( first.Modified && last.Modified && session.HistoryCount == 0 );
        host.WhileShown = null;
        host.Refused = null;
        await Apply( [ last.Path ], true, "refresh draft" );
        Assert.True( first.Modified && !last.Modified && session.HistoryCount == 1 );
        return;

        SourceBuffer Edit( string path )
        {
            var buffer = session.Open( BookSide.Revision, path );
            session.UpdateDraft( buffer, buffer.Draft + "\n" );
            return buffer;
        }

        async Task Apply( HashSet<string>? chosen, bool current, params string[] shown )
        {
            host.Answer = chosen is null ? null : new( PendingDraftAction.ApplySelected, SelectedPaths: chosen );
            await actions.ApplySelectedAsync( first.Path, () => current, TestContext.Current.CancellationToken );
            Assert.Equal( shown, host.Shown() );
        }
    }

    // #581. Answers both lists. The log keeps what the commands showed in the order in which they did it.
    private sealed class DraftHost( EditingSession session ) : IPendingDraftHost
    {
        private readonly List<string> _log = [];

        public EditingSession Session => session;

        public bool Closed => false;

        public PendingDraftChoice? Answer { get; set; }

        /// <summary>What happens in the workspace while a list is open.</summary>
        public Action? WhileShown { get; set; }

        /// <summary>The command that the workspace refuses now.</summary>
        public string? Refused { get; set; }

        public string[] Shown() => TakeShown( _log );

        public bool CommandRefused( string id ) => id == Refused;

        public Task<PendingDraftChoice?> PendingDraftsAsync( PendingChanges changes, string? activePath )
        {
            Assert.Equal( session.Buffers.Count( buffer => buffer.Modified ), changes.Drafts.Length );
            WhileShown?.Invoke();
            return Task.FromResult( Answer );
        }

        public async Task<T> ShowAsync<T>( DialogView view )
        {
            Assert.IsType<PendingDraftsDialog>( view );
            return ( T ) ( object ) ( await PendingDraftsAsync( session.CaptureChanges(), null ) )!;
        }

        public Task OpenDraftAsync( SourceBuffer draft ) => Log( "open " + draft.Path );

        public Task RefreshAfterDraftEditAsync() => Log( "refresh draft" );

        public Task RefreshAfterStructureChangeAsync() => Log( "refresh book" );

        public void Report( string message ) => _log.Add( message );

        private Task Log( string entry )
        {
            _log.Add( entry );
            return Task.CompletedTask;
        }
    }
}
