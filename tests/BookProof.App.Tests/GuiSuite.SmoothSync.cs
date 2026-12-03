internal sealed partial class GuiSuite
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

    /// <summary>The follower offset that shows the block and share the follower's reading names.</summary>
    private static double FollowerTarget( StudioWindow studio )
    {
        var reading = studio.State.ViewFor( BookSide.Original, studio.State.ReadingResources[ BookSide.Original ] ).Reading!;
        return studio.Views[ BookSide.Original ].DesignBlockOffset( reading.Location.Path, reading.Location.BlockIndex!.Value, reading.Fraction )!.Value;
    }

    private void SmoothSyncChecks()
    {
        Test( "Locked synchronization glides the follower in bounded steps and lands exactly on the leader's anchor",
            () =>
        {
            var ( studio, leader, follower ) = OpenLockedDesignBooks();
            var offsets = new List<double>();
            follower.ScrollChanged += ( _, _ ) => offsets.Add( follower.Offset.Y );
            var start = follower.Offset.Y;
            WheelOver( studio, leader );
            leader.Offset = new( 0, leader.Viewport.Height * 2.5 );
            SettleSynchronization( studio );
            var target = FollowerTarget( studio );
            var steps = offsets.Prepend( start ).Zip( offsets, ( from, to ) => Math.Abs( to - from ) ).ToArray();
            Check( offsets.Count >= 3 && Math.Abs( follower.Offset.Y - target ) < 1
                && steps.All( step => step <= follower.Viewport.Height * SyncScrollAnimator.MaximumStepViewportShare + 1 )
                && offsets.Zip( offsets.Skip( 1 ), ( from, to ) => Math.Sign( to - from ) ).Distinct().Count( sign => sign != 0 ) <= 1,
                $"The follower did not glide onto its target: {string.Join( ", ", offsets.Select( offset => offset.ToString( "0" ) ) )} → target {target:0}" );

            Execute( studio, "sync-smooth" );
            offsets.Clear();
            WheelOver( studio, leader );
            leader.Offset = new( 0, leader.Viewport.Height * .5 );
            SettleSynchronization( studio );
            Check( !studio.State.SmoothSync && offsets.Count == 1 && Math.Abs( follower.Offset.Y - FollowerTarget( studio ) ) < 1,
                $"Without smooth synchronization the follower did not show its target at once: {string.Join( ", ", offsets.Select( offset => offset.ToString( "0" ) ) )}" );
            studio.CloseTestSession();
        } );

        Test( "Locked synchronization moves the follower while the leader keeps scrolling",
            () =>
        {
            var ( studio, leader, follower ) = OpenLockedDesignBooks();
            var start = follower.Offset.Y;
            var watch = System.Diagnostics.Stopwatch.StartNew();
            var movedDuringScroll = false;
            WheelOver( studio, leader );
            for ( var step = 1; step <= SmoothSyncScrollSteps; step ++ )
            {
                leader.Offset = new( 0, leader.Viewport.Height * .15 * step );
                while ( watch.Elapsed < SmoothSyncScrollInterval * step )
                {
                    Dispatcher.UIThread.RunJobs();
                    Thread.Sleep( 1 );
                }

                movedDuringScroll |= step < SmoothSyncScrollSteps && Math.Abs( follower.Offset.Y - start ) > 1;
            }

            SettleSynchronization( studio );
            Check( movedDuringScroll && Math.Abs( follower.Offset.Y - FollowerTarget( studio ) ) < 1,
                $"The follower waited for the scrolling to stop: moved during scroll {movedDuringScroll}, {follower.Offset.Y:0} vs {FollowerTarget( studio ):0}" );
            studio.CloseTestSession();
        } );

        Test( "Cancelling a smooth synchronization stops its follower where it is and leaves the next synchronization in charge",
            () =>
        {
            var ( studio, leader, follower ) = OpenLockedDesignBooks();
            var start = follower.Offset.Y;
            WheelOver( studio, leader );
            leader.Offset = new( 0, leader.Viewport.Height * 2.5 );
            PumpFramesUntil( () => Math.Abs( follower.Offset.Y - start ) > 1 );
            var cancelledAt = follower.Offset.Y;
            var remaining = Math.Abs( FollowerTarget( studio ) - cancelledAt );

            // Choosing the synchronization group again cancels the running synchronization.
            Execute( studio, "sync-books" );
            PumpFramesFor( SmoothSyncCancelObservation );
            Check( Math.Abs( cancelledAt - start ) > 1 && remaining > 1 && follower.Offset.Y == cancelledAt,
                $"The cancelled motion kept moving the follower: {start:0} → {cancelledAt:0} at cancel → {follower.Offset.Y:0}, {remaining:0} short of its target" );

            WheelOver( studio, leader );
            leader.Offset = new( 0, leader.Viewport.Height * .5 );
            SettleSynchronization( studio );
            PumpFramesFor( SmoothSyncCancelObservation );
            Check( Math.Abs( follower.Offset.Y - FollowerTarget( studio ) ) < 1,
                $"The next synchronization did not decide the follower's position: {follower.Offset.Y:0} vs {FollowerTarget( studio ):0}" );
            studio.CloseTestSession();
        } );
    }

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
        var watch = System.Diagnostics.Stopwatch.StartNew();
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

    /// <summary>Runs every animation frame that becomes due within <paramref name="duration"/>.</summary>
    private static void PumpFramesFor( TimeSpan duration )
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        while ( watch.Elapsed < duration )
        {
            Dispatcher.UIThread.RunJobs();
            Thread.Sleep( 1 );
        }
    }
}
