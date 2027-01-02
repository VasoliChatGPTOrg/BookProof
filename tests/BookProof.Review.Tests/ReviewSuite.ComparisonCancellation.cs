using Vipl.BookProof.Modules;
using Xunit;

namespace Vipl.BookProof.Review.Tests;

public sealed partial class ReviewSuite
{
    // #741. Cancel returns normally from the progress host without publishing the replacement analysis.
    [ Theory( DisplayName = "Stopping a scope change retains the last comparison and its decisions without recomputing it" ) ]
    [ InlineData( false ) ]
    [ InlineData( true ) ]
    public Task StopsScopeChange( bool dirty ) => WithQueue( async ( decisions, session, queue ) =>
    {
        using ReviewAnalysis analysis = new( _ => [] );
        var token = TestContext.Current.CancellationToken;
        session.MarkReviewed( queue.Focus!, true );
        if ( !dirty )
        {
            session.MarkSaved();
        }
        Assert.True( await analysis.PrepareAsync( session.Project, session.ChangeVersion, ct: token ) );
        var previous = Assert.IsType<Comparison>( analysis.CurrentComparison( session ) );
        var options = session.Project.Options;
        var restored = 0;
        var applied = 0;
        var stop = true;
        var router = ScopeCommands( decisions, analysis, RefreshAsync, () => applied ++, () => restored ++ );

        Assert.Null( await router.ExecuteAsync( "compare-notes" ) );
        Assert.Equal( ( 1, 0 ), ( restored, applied ) );
        Assert.Equal( options, session.Project.Options );
        Assert.Equal( dirty, session.Dirty );
        Assert.Same( previous, analysis.CurrentComparison( session ) );
        Assert.Contains( queue.Focus!.Fingerprint, session.Project.Reviewed );
        Assert.Equal( 1, analysis.ComparisonRuns );

        stop = false;
        Assert.Null( await router.ExecuteAsync( "compare-notes" ) );
        Assert.Equal( ( 1, 1 ), ( restored, applied ) );
        Assert.Equal( TextScope.Footnotes, analysis.CurrentComparison( session )!.Options.Scope );
        Assert.Equal( 2, analysis.ComparisonRuns );
        return;

        async Task RefreshAsync()
        {
            Assert.Equal( TextScope.Footnotes, session.Project.Options.Scope );
            if ( !stop )
            {
                Assert.True( await analysis.PrepareAsync( session.Project, session.ChangeVersion, ct: token ) );
            }
        }
    } );

    // #741. A pending comparison cannot revert newer choices or claim success for another revision.
    [ Theory( DisplayName = "Stopping an obsolete comparison leaves newer settings and replacement books alone" ) ]
    [ InlineData( false ) ]
    [ InlineData( true ) ]
    public Task StopsSupersededScopeChange( bool replaceBook ) => WithQueue( async ( decisions, session, _ ) =>
    {
        using ReviewAnalysis analysis = new( _ => [] );
        Assert.True( await analysis.PrepareAsync( session.Project, session.ChangeVersion, ct: TestContext.Current.CancellationToken ) );
        TaskCompletionSource stop = new( TaskCreationOptions.RunContinuationsAsynchronously );
        var router = ScopeCommands( decisions, analysis, () => stop.Task, () => Assert.Fail(), () => Assert.Fail() );
        var pending = router.ExecuteAsync( "compare-notes" );
        Assert.False( pending.IsCompleted );
        if ( replaceBook )
        {
            session.SetBook( BookSide.Revision, await QueueBook( "newer", "other" ) );
        }
        else
        {
            session.ChangeComparisonOptions( session.Project.Options with
            {
                Scope = TextScope.MainText
            } );
        }
        var version = session.ChangeVersion;
        stop.SetResult();
        Assert.Null( await pending );
        Assert.Equal( version, session.ChangeVersion );
    } );

    private static CommandRegistry<ICommandDeclaration> ScopeCommands( ReviewSession decisions, ReviewAnalysis analysis,
        Func<Task> refresh, Action applied, Action restored )
    {
        CommandRegistry<ICommandDeclaration> router = new( () => null, () => [] );
        ComparisonCommands commands = new( () => decisions, key => key );
        commands.Register( router, refresh, ( _, _ ) => applied(), analysis, restored );
        return router;
    }
}
