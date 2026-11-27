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
    }

    /// <summary>Leader scroll steps closer together than the synchronization interval, which only a pause ends when it debounces.</summary>
    private const int SmoothSyncScrollSteps = 16;
    private static readonly TimeSpan SmoothSyncScrollInterval = TimeSpan.FromMilliseconds( 40 );
}
