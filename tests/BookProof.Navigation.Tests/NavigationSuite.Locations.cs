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
        await navigator.OpenAsync( Target( 3 ) );
        ready.SetResult();
        await earlier;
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
        await navigator.OpenAsync( Target( 2 ) );
        Assert.Equal( edit, buffer.Modified );
        Assert.Equal( edit, visits.Count == 0 );
    }

    private static DocumentLocation Target( int offset ) => new( Revision, Chapter )
    {
        SourceOffset = offset
    };

    private static BookLocationNavigator Navigator( EditingSession session, Action capture, Func<Task> refresh, List<DocumentLocation> visits ) =>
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
            new( ( location, _ ) => visits.Add( location ), ( location, _ ) => visits.Add( location ), _ => throw new InvalidOperationException() ) );
}
