using Vipl.BookProof.Core;
using Xunit;

namespace Vipl.BookProof.Navigation.Tests;

public sealed partial class NavigationSuite
{
    // #684 and #436. A delayed contents jump must not overwrite a later destination in the very same chapter.
    [ Fact ]
    public async Task LatestChapterJumpOwnsSelection()
    {
        var session = await OpenRevisionAsync();
        TaskCompletionSource ready = new( TaskCreationOptions.RunContinuationsAsynchronously );
        var visits = new List<DocumentLocation>();
        var captures = 0;
        var navigator = Navigator( session, () => captures ++, () => captures == 1 ? ready.Task : Task.CompletedTask, visits );
        var earlier = navigator.OpenAsync( Target( 1 ) );
        Assert.False( earlier.IsCompleted );

        // #414 ("back/forward navigation history"): only a place that the view shows becomes a step of the history.
        Assert.True( await navigator.OpenAsync( Target( 3 ) ) );
        ready.SetResult();
        Assert.False( await earlier );
        Assert.Equal( 2, captures );
        Assert.Equal( Target( 3 ), Assert.Single( visits ) );
        var view = session.Workspace.ViewFor( Revision, Chapter );
        Assert.Equal( 3, view.SelectionStart );
        Assert.Equal( view.SelectionStart, view.SelectionEnd );
        Assert.Equal( Target( 3 ), view.Position );
    }

    // #684. A draft may change while the workspace is rebuilding. Its old offset no longer identifies the heading.
    [ Theory ]
    [ InlineData( true ) ]
    [ InlineData( false ) ]
    public async Task ChecksChapterRevisionBeforeReveal( bool edit )
    {
        var session = await OpenRevisionAsync();
        var buffer = session.Open( Revision, Chapter );
        var visits = new List<DocumentLocation>();
        var navigator = Navigator( session,
            () =>
{
},
            () =>
        {
            if ( edit )
            {
                session.UpdateDraft( buffer, buffer.Draft.Replace( "judgement", "decision", StringComparison.Ordinal ) );
            }
            return Task.CompletedTask;
        },
            visits );
        Assert.Equal( !edit, await navigator.OpenAsync( Target( 2 ) ) );
        Assert.Equal( edit, buffer.Modified );
        Assert.Equal( edit, visits.Count == 0 );
    }

    // #414 ("Exact fragment navigation", "back/forward navigation history", "preserve selection and scroll on reflow"). The contents go to a place, which then stands at the top. A result or an error is only
    // shown in its text. Back brings the viewport itself. A chapter from the list of files moved nothing in the view of the whole book, where it only became the active one.
    [ Fact( DisplayName = "A jump of the reader goes to its place, a result is only shown, Back brings the viewport, and a chapter is found in the whole book as well" ) ]
    public async Task EveryJumpArrivesInItsOwnWay()
    {
        var session = await OpenRevisionAsync();
        List<( string Way, DocumentLocation Place, double Fraction )> visits = [];
        var navigator = Navigator( session,
            () =>
            {
            },
            () => Task.CompletedTask,
            new PlaceActions( ( place, _ ) => visits.Add( ( "show", place, 0 ) ),
                ( place, _ ) => visits.Add( ( "go", place, 0 ) ),
                viewport => visits.Add( ( "return", viewport.Location, viewport.Fraction ) ) ) );
        ReadingPosition left = new( Beginning with
        {
            BlockIndex = 1
        }, 0.25 );
        await Opens( Target( 2 ), goes: false, ( "show", Target( 2 ), 0 ) );
        await Opens( Target( 2 ), goes: true, ( "go", Target( 2 ), 0 ) );
        await Opens( Beginning, goes: true, ( "go", Beginning, 0 ) );
        await Opens( left, goes: false, ( "return", left.Location, 0.25 ) );
        Assert.False( await navigator.OpenAsync( null ) );
        Assert.Empty( visits );

        // One chapter in a view of its own is there as soon as it is the active one.
        session.Workspace.Mode = WorkMode.Edit;
        Assert.True( await navigator.OpenAsync( Beginning ) );
        Assert.Empty( visits );
        session.Workspace.Scope = BookViewScope.EntireEpub;
        await Opens( Beginning, goes: false, ( "return", Beginning with
        {
            BlockIndex = 0
        }, 0 ) );
        session.Workspace.ViewFor( Revision, Chapter ).Reading = left;
        await Opens( Beginning, goes: false, ( "return", left.Location, 0.25 ) );
        return;

        async Task Opens( object target, bool goes, ( string, DocumentLocation, double ) arrival )
        {
            Assert.True( await navigator.OpenAsync( target, goes: goes ) );
            Assert.Equal( arrival, Assert.Single( visits ) );
            visits.Clear();
        }
    }

    private static DocumentLocation Beginning { get; } = new( Revision, Chapter );

    private static DocumentLocation Target( int offset ) => new( Revision, Chapter )
    {
        SourceOffset = offset
    };

    private static BookLocationNavigator Navigator( EditingSession session, Action capture, Func<Task> refresh, List<DocumentLocation> visits ) =>
        Navigator( session,
            capture,
            refresh,
            new PlaceActions( ( location, _ ) => visits.Add( location ), ( location, _ ) => visits.Add( location ), _ => throw new InvalidOperationException() ) );

    private static BookLocationNavigator Navigator( EditingSession session, Action capture, Func<Task> refresh, PlaceActions place ) =>
        new( () => session,
            () => throw new InvalidOperationException(),
            capture,
            ( side, path ) =>
        {
            session.Workspace.ActiveSide = side;
            session.Workspace.ActivePath = path;
        },
            ( _, offset ) => Target( offset ),
            refresh,
            place );
}
