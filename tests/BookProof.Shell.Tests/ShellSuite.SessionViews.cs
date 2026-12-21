using Avalonia.Headless.XUnit;
using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.Modules;
using Xunit;

namespace Vipl.BookProof.Shell.Tests;

public sealed partial class ShellSuite
{
    // #648 ("scoped module participants; typed events, activation/reset/cancellation/disposal"; "Tests for session switch")
    // and #661 ("no global fan-out list"; its review comment 7894523472: "verify that activation and teardown execute
    // once per session"). The window features register their views; the replacement of the document opens and ends them.
    [ AvaloniaFact( DisplayName = "Each document a window shows gets one view of every registered feature, started after the module participants and ended once" ) ]
    public void SessionViewLifecycle()
    {
        EditingSession firstBook = new(), secondBook = new();
        ViewingWindow window = new( Factory );
        var views = window.Views;
        List<RecordedView> opened = [];
        var starts = 0;
        views.Add( () =>
        {
            RecordedView view = new( () => window.Shown?.Participants.Find<ShellSession>() );
            opened.Add( view );
            return view;
        } );
        views.Add( () => starts ++ );

        window.Show( firstBook );
        Assert.True( opened.Count == 1 && starts == 1 && opened[ 0 ].Started.SequenceEqual( [ firstBook ] ) );
        Assert.True( opened[ 0 ].SeenAtStart is ShellSession, "The view started before the module participants of its scope were reachable." );
        firstBook.Touch();
        Assert.True( opened[ 0 ].Changes == 1 && window.Refreshed == 1 );

        window.Show( secondBook );
        Assert.True( opened.Count == 2 && starts == 2 && opened[ 0 ].Ended == 1 && opened[ 0 ].Started.Count == 1 );
        Assert.True( opened[ 1 ].Started.SequenceEqual( [ secondBook ] ) && opened[ 1 ].Ended == 0 );
        firstBook.Touch();
        Assert.True( opened[ 0 ].Changes == 1 && opened[ 1 ].Changes == 0 && window.Refreshed == 1 );
        secondBook.Touch();
        Assert.True( opened[ 1 ].Changes == 1 && window.Refreshed == 2 );

        var last = window.Shown!;
        last.Dispose();
        last.Dispose();
        secondBook.Touch();
        Assert.True( opened[ 1 ].Ended == 1 && opened[ 1 ].Changes == 1 && window.Refreshed == 2 && last.Participants.Find<ShellSession>() is null );
    }

    // #648 ("Tests for ... multiple windows"). Two windows that show one document keep separate views; closing one window
    // ends only its own. A feature that attaches late joins the open document, and a closed document starts nothing.
    [ AvaloniaFact( DisplayName = "A second window keeps its own views of the same document, a feature attached later joins the open document, and nothing starts in a closed one" ) ]
    public void SessionViewsPerWindow()
    {
        EditingSession session = new();
        SessionObservation? left = null, right = null;
        RecordedView? leftView = null, rightView = null, late = null;
        SessionViews leftViews = new( () => left ), rightViews = new( () => right );
        leftViews.Add( () => leftView = new() );
        rightViews.Add( () => rightView = new() );
        left = Observe();
        leftViews.OpenIn( left );
        right = Observe();
        rightViews.OpenIn( right );
        Assert.True( leftView is not null && rightView is not null && !ReferenceEquals( leftView, rightView ) );
        Assert.True( leftView.Started.Count == 1 && rightView.Started.Count == 1 );

        rightViews.Add( () => late = new() );
        Assert.True( late?.Started.SequenceEqual( [ session ] ) == true && leftView.Started.Count == 1 && rightView.Started.Count == 1 );
        session.Touch();
        Assert.True( leftView.Changes == 1 && rightView.Changes == 1 && late.Changes == 1 );

        var closed = left;
        left = null;
        closed.Dispose();
        session.Touch();
        Assert.True( leftView is { Changes: 1, Ended: 1 } && rightView is { Changes: 2, Ended: 0 } && late is { Changes: 2, Ended: 0 } );

        var created = 0;
        leftViews.Add( () =>
        {
            created ++;
            return new RecordedView();
        } );
        RecordedView refused = new();
        closed.Open( refused );
        Assert.True( created == 0 && refused.Started.Count == 0 && refused.Ended == 1 );
        right.Dispose();
        Assert.True( rightView.Ended == 1 && late.Ended == 1 );
        return;

        SessionObservation Observe() => new( session, current => new( Factory, current ), deliver => deliver(), _ => true, _ =>
        {
        } );
    }

    // #648 ("stale-result rules"; "disposal of absent/present modules"). A composition without any module still opens and
    // ends the window views. A view that replaces the document while views open, or edits it while they are notified,
    // leaves the superseded document and the superseded change to no later view and to no refresh.
    [ AvaloniaFact( DisplayName = "A view that replaces or edits the document leaves the superseded document and change to no later view" ) ]
    public async Task SessionViewReentrancy()
    {
        await using var bare = ModuleComposition.Build( new ServiceCollection(), [] );
        EditingSession firstBook = new(), secondBook = new();
        ViewingWindow window = new( bare.GetRequiredService<IServiceScopeFactory>() );
        var views = window.Views;
        List<RecordedView> later = [];
        var replace = true;
        var edit = false;
        views.Add( () => new RecordedView( started: ReplaceOnce, changed: EditOnce ) );
        views.Add( () =>
        {
            RecordedView view = new();
            later.Add( view );
            return view;
        } );

        window.Show( firstBook );
        Assert.True( later.Count == 2 && later[ 0 ].Started.SequenceEqual( [ secondBook ] ) && later[ 0 ].Ended == 0 );
        Assert.True( later[ 1 ].Started.Count == 0 && later[ 1 ].Ended == 1, "A view of the replaced document started after the replacement." );
        firstBook.Touch();
        Assert.True( later.All( view => view.Changes == 0 ) && window.Refreshed == 0 );

        edit = true;
        secondBook.Touch();
        Assert.True( later[ 0 ].Changes == 1 && window.Refreshed == 1, "The superseded change reached a later view or the refresh." );
        window.Shown!.Dispose();
        Assert.Equal( 1, later[ 0 ].Ended );
        return;

        void ReplaceOnce()
        {
            if ( !replace )
                return;

            replace = false;
            window.Show( secondBook );
        }

        void EditOnce()
        {
            if ( !edit )
                return;

            edit = false;
            secondBook.Touch();
        }
    }

    // #648 ("explicit change notifications" in its title; "stale-result rules"; "avoid bus as RPC or implicit ordering").
    // A feature states what it does on a change where it registers. The delivery reaches it for the document its view
    // belongs to and only while that change is the latest, so the owner of the delivery lists no feature.
    [ AvaloniaFact( DisplayName = "A registered feature follows each latest change of the shown document and none of a replaced or ended one" ) ]
    public void SessionViewReactions()
    {
        EditingSession firstBook = new(), secondBook = new();
        ViewingWindow window = new( Factory );
        var views = window.Views;
        List<string> seen = [];
        var edit = false;
        views.Add( () => seen.Add( "start" ), EditOnce );
        views.OnChange( () => seen.Add( "follower" ) );

        window.Show( firstBook );
        Assert.Equal( [ "start" ], seen );
        firstBook.Touch();
        Assert.Equal( [ "start", "feature", "follower" ], seen );

        seen.Clear();
        edit = true;
        firstBook.Touch();
        // The feature edited the document while it was told: the superseded change reaches no later feature, the edit reaches each once.
        Assert.Equal( [ "feature", "feature", "follower" ], seen );

        seen.Clear();
        window.Show( secondBook );
        firstBook.Touch();
        Assert.Equal( [ "start" ], seen );
        views.OnChange( () => seen.Add( "late" ) );
        secondBook.Touch();
        Assert.Equal( [ "start", "feature", "follower", "late" ], seen );

        seen.Clear();
        window.Shown!.Dispose();
        secondBook.Touch();
        Assert.Empty( seen );
        return;

        void EditOnce()
        {
            seen.Add( "feature" );
            if ( !edit )
                return;

            edit = false;
            firstBook.Touch();
        }
    }

    /// <summary>
    /// The steps of a window that shows documents (#648), in the window's order: the previous observation ends before
    /// the next opens, and the next is reachable before its views start.
    /// </summary>
    private sealed class ViewingWindow( IServiceScopeFactory factory )
    {
        internal SessionObservation? Shown { get; private set; }

        internal SessionViews Views => field ??= new( () => Shown );

        internal int Refreshed { get; private set; }

        internal void Show( EditingSession session )
        {
            var previous = Shown;
            Shown = null;
            previous?.Dispose();
            Shown = new( session, current => new( factory, current ), deliver => deliver(), _ => true, _ => Refreshed ++ );
            Views.OpenIn( Shown );
        }
    }

    /// <summary>A window view that records its lifecycle (#648): the documents it started for, the changes it saw and how often it ended.</summary>
    private sealed class RecordedView( Func<object?>? probe = null, Action? started = null, Action? changed = null ) : ISessionParticipant<EditingSession>
    {
        internal List<EditingSession> Started { get; } = [];

        /// <summary>What the probe found when the view started.</summary>
        internal object? SeenAtStart { get; private set; }

        internal int Changes { get; private set; }

        internal int Ended { get; private set; }

        public void Activate( EditingSession session )
        {
            Started.Add( session );
            SeenAtStart = probe?.Invoke();
            started?.Invoke();
        }

        public void OnChanged()
        {
            Changes ++;
            changed?.Invoke();
        }

        public void Dispose() => Ended ++;
    }
}
