using System.Diagnostics;
using System.Globalization;

namespace Vipl.BookProof.App.Tests;

public sealed partial class SynchronizationChecks
{
    /// <summary>Two whole navigation books in locked synchronization, the Revision leading, with both Design viewports.</summary>
    private ( StudioWindow Studio, ScrollViewer Leader, ScrollViewer Follower ) OpenLockedDesignBooks()
    {
        var ( studio, _, _ ) = OpenNavigationBooks();
        Execute( studio, "sync-books", "sync-locked", "entire-epub" );
        studio.ActivateBookSource( BookSide.Revision, "second.xhtml" );
        studio.UpdateLayout();
        return ( studio, studio.Views[ BookSide.Revision ].DesignScroll!, studio.Views[ BookSide.Original ].DesignScroll! );
    }

    /// <summary>
    /// The follower offset that shows the block and share the follower's reading names. Since #738 ("Corresponding passages stay in view") a place also says how much of
    /// the empty space before the block is shown, so a follower of a leader in the rest of a sheet no longer skips to the next passage.
    /// </summary>
    private static double FollowerTarget( StudioWindow studio )
    {
        var reading = studio.State.ViewFor( BookSide.Original, studio.State.ReadingResources[ BookSide.Original ] ).Reading!;
        return studio.Views[ BookSide.Original ].DesignBlockOffset( reading.Location.Path, reading.Location.BlockIndex!.Value, reading.Fraction, reading.SpaceLeft )!.Value;
    }

    /// <summary>Whether the follower shows the position its reading names, within a pixel.</summary>
    private static bool OnTarget( StudioWindow studio, ScrollViewer follower ) =>
        Math.Abs( follower.Offset.Y - FollowerTarget( studio ) ) < 1;

    /// <summary>Runs a scenario over locked Design books and closes its session.</summary>
    private void SmoothSyncTest( Action<StudioWindow, ScrollViewer, ScrollViewer> scenario )
    {
        var ( studio, leader, follower ) = OpenLockedDesignBooks();
        scenario( studio, leader, follower );
    }

    [ AvaloniaFact( DisplayName = "Locked synchronization glides the follower in bounded steps and lands exactly on the leader's anchor" ) ]
    public void LockedSynchronizationGlidesFollowerInBoundedSteps() => SmoothSyncTest( ( studio, leader, follower ) =>
    {
        var offsets = new List<double>();
        follower.ScrollChanged += ( _, _ ) => offsets.Add( follower.Offset.Y );
        var start = follower.Offset.Y;
        WheelOver( studio, leader );
        leader.Offset = new( 0, leader.Viewport.Height * 2.5 );
        SettleSynchronization( studio );
        var target = FollowerTarget( studio );
        var steps = offsets.Prepend( start ).Zip( offsets, ( from, to ) => Math.Abs( to - from ) ).ToArray();
        Assert.True( offsets.Count >= 3 && Math.Abs( follower.Offset.Y - target ) < 1
            && steps.All( step => step <= follower.Viewport.Height * SyncScrollAnimator.MaximumStepViewportShare + 1 )
            && offsets.Zip( offsets.Skip( 1 ), ( from, to ) => Math.Sign( to - from ) ).Distinct().Count( sign => sign != 0 ) <= 1,
            $"The follower did not glide onto its target: {string.Join( ", ", offsets.Select( offset => offset.ToString( "0", CultureInfo.InvariantCulture ) ) )} → target {target:0}" );

        // #738. Both panes show the same book at the same size, so the leader's anchor stands at the leader's own offset.
        Assert.Equal( leader.Offset.Y, follower.Offset.Y, 1.0 );

        Execute( studio, "sync-smooth" );
        offsets.Clear();
        WheelOver( studio, leader );
        leader.Offset = new( 0, leader.Viewport.Height * .5 );
        SettleSynchronization( studio );
        Assert.True( !studio.State.SmoothSync && offsets.Count == 1 && OnTarget( studio, follower ),
            $"Without smooth synchronization the follower did not show its target at once: {string.Join( ", ", offsets.Select( offset => offset.ToString( "0", CultureInfo.InvariantCulture ) ) )}" );
    } );

    [ AvaloniaFact( DisplayName = "Locked synchronization moves the follower while the leader keeps scrolling" ) ]
    public void LockedSynchronizationMovesFollower() => SmoothSyncTest( ( studio, leader, follower ) =>
    {
        // #675. Finish opening the second chapter before measuring motion caused by the wheel.
        SettleSynchronization( studio );
        var start = follower.Offset.Y;
        var movedDuringScroll = false;
        WheelOver( studio, leader );
        for ( var step = 1; step <= SmoothSyncScrollSteps; step ++ )
        {
            leader.Offset = new( 0, leader.Viewport.Height * .15 * step );
            // ScrollChanged publishes a reading at layout. Deliver each step before timing its frames on headless macOS.
            studio.UpdateLayout();
            PumpFramesFor( SmoothSyncScrollInterval );

            movedDuringScroll |= step < SmoothSyncScrollSteps && Math.Abs( follower.Offset.Y - start ) > 1;
        }

        SettleSynchronization( studio );
        Assert.True( movedDuringScroll && OnTarget( studio, follower ),
            $"The follower waited for the scrolling to stop: moved during scroll {movedDuringScroll}, {follower.Offset.Y:0} vs {FollowerTarget( studio ):0}" );
    } );

    [ AvaloniaFact( DisplayName = "Cancelling a smooth synchronization stops its follower where it is and leaves the next synchronization in charge" ) ]
    public void CancellingSmoothSynchronizationStopsFollower() => SmoothSyncTest( ( studio, leader, follower ) =>
    {
        var start = follower.Offset.Y;
        WheelOver( studio, leader );
        leader.Offset = new( 0, leader.Viewport.Height * 2.5 );
        PumpFramesUntil( () => Math.Abs( follower.Offset.Y - start ) > 1 );
        var cancelledAt = follower.Offset.Y;
        var remaining = Math.Abs( FollowerTarget( studio ) - cancelledAt );

        // Choosing the synchronization group again cancels the running synchronization.
        Execute( studio, "sync-books" );
        PumpFramesFor( SmoothSyncCancelObservation );
        Assert.True( Math.Abs( cancelledAt - start ) > 1 && remaining > 1 && follower.Offset.Y == cancelledAt,
            $"The cancelled motion kept moving the follower: {start:0} → {cancelledAt:0} at cancel → {follower.Offset.Y:0}, {remaining:0} short of its target" );

        WheelOver( studio, leader );
        leader.Offset = new( 0, leader.Viewport.Height * .5 );
        SettleSynchronization( studio );
        PumpFramesFor( SmoothSyncCancelObservation );
        Assert.True( OnTarget( studio, follower ),
            $"The next synchronization did not decide the follower's position: {follower.Offset.Y:0} vs {FollowerTarget( studio ):0}" );
    } );

    /// <summary>Leader scroll steps closer together than the synchronization interval, which only a pause ends when it debounces.</summary>
    private const int SmoothSyncScrollSteps = 16;

    private static readonly TimeSpan SmoothSyncScrollInterval = TimeSpan.FromMilliseconds( 40 );

    /// <summary>How long a cancelled motion is watched for further frames, many times the animator's frame interval.</summary>
    private static readonly TimeSpan SmoothSyncCancelObservation = TimeSpan.FromMilliseconds( 300 );

    /// <summary>The longest a test waits for a smooth follower to start moving.</summary>
    private static readonly TimeSpan SmoothSyncStartTimeout = TimeSpan.FromSeconds( 10 );

    /// <summary>Runs animation frames until <paramref name="condition"/> holds; fails after <see cref="SmoothSyncStartTimeout"/>.</summary>
    private static void PumpFramesUntil( Func<bool> condition )
    {
        var watch = Stopwatch.StartNew();
        while ( !condition() )
        {
            if ( watch.Elapsed > SmoothSyncStartTimeout )
            {
                throw new TimeoutException( "The smooth synchronization did not start moving its follower." );
            }

            Dispatcher.UIThread.RunJobs();
            Thread.Sleep( 1 );
        }
    }
}
