using Avalonia.Threading;

namespace BookProof.App.Workspace;

/// <summary>
/// Moves synchronized followers smoothly toward targets that may change while they move. Each frame closes a share of the
/// remaining distance, so a follower accelerates toward a new target and slows down as it arrives; no frame moves it more
/// than a share of its viewport, a far target is approached from one viewport away so long jumps do not crawl, and the
/// target is read again every frame, so layout that changes under the motion still ends exactly on it.
/// </summary>
internal sealed class SyncScrollAnimator
{
    /// <summary>The remaining distance shrinks by e every this many milliseconds.</summary>
    private const double TimeConstantMilliseconds = 70;

    /// <summary>No frame moves a follower more than this share of its viewport height.</summary>
    internal const double MaximumStepViewportShare = .35;

    /// <summary>A target farther than this many viewports is approached from one viewport away.</summary>
    private const double FarJumpViewports = 3;

    /// <summary>A follower this close to its target, in device-independent pixels, lands on it.</summary>
    private const double SettledDistance = .5;

    private static readonly TimeSpan FrameInterval = TimeSpan.FromMilliseconds( 16 );

    private sealed class Motion( Func<double> current, Action<double> apply, Func<double?> target, Func<double> viewport )
    {
        internal Func<double> Current { get; set; } = current;
        internal Action<double> Apply { get; set; } = apply;
        internal Func<double?> Target { get; set; } = target;
        internal Func<double> Viewport { get; set; } = viewport;
        internal TaskCompletionSource Arrived { get; } = new( TaskCreationOptions.RunContinuationsAsynchronously );
    }

    private readonly Dictionary<object, Motion> _motions = [];
    private readonly System.Diagnostics.Stopwatch _clock = new();
    private bool _running;

    internal bool IsMoving( object follower ) => _motions.ContainsKey( follower );

    /// <summary>
    /// Moves a follower toward the target its function reports, or retargets its running motion without a jump. The task
    /// completes when the follower lands on the target or stops for another reason.
    /// </summary>
    internal Task MoveAsync( object follower, Func<double> current, Action<double> apply, Func<double?> target, Func<double> viewport )
    {
        if ( _motions.TryGetValue( follower, out var running ) )
        {
            running.Current = current;
            running.Apply = apply;
            running.Target = target;
            running.Viewport = viewport;
            return running.Arrived.Task;
        }

        var motion = new Motion( current, apply, target, viewport );
        _motions[ follower ] = motion;
        if ( !_running )
        {
            _running = true;
            _ = RunFramesAsync();
        }

        return motion.Arrived.Task;
    }

    /// <summary>Stops a follower where it is, for example when the reader takes it over.</summary>
    internal void Stop( object follower )
    {
        if ( _motions.Remove( follower, out var motion ) )
        {
            motion.Arrived.TrySetResult();
        }
    }

    /// <summary>Moves the followers a frame at a time on the UI thread until none is left.</summary>
    private async Task RunFramesAsync()
    {
        _clock.Restart();
        var moving = true;
        while ( moving )
        {
            await Task.Delay( FrameInterval ).ConfigureAwait( false );
            moving = await Dispatcher.UIThread.InvokeAsync( NextFrame, DispatcherPriority.Render );
        }
    }

    /// <summary>Moves every follower one frame and reports whether any is still moving; a failing follower stops them all.</summary>
    private bool NextFrame()
    {
        try
        {
            Frame();
        }
        catch
        {
            StopAll();
            _running = false;
            throw;
        }

        _running = _motions.Count > 0;
        return _running;
    }

    private void Frame()
    {
        var elapsed = Math.Max( FrameInterval.TotalMilliseconds, _clock.Elapsed.TotalMilliseconds );
        _clock.Restart();
        var share = 1 - Math.Exp( - elapsed / TimeConstantMilliseconds );
        foreach ( var ( follower, motion ) in _motions.ToArray() )
        {
            if ( Step( motion, share ) )
            {
                Stop( follower );
            }
        }
    }

    /// <summary>Moves a follower one frame and reports whether it arrived or lost its target.</summary>
    private static bool Step( Motion motion, double share )
    {
        if ( motion.Target() is not { } target )
            return true;
        var current = motion.Current();
        var distance = target - current;
        if ( Math.Abs( distance ) <= SettledDistance )
        {
            motion.Apply( target );
            return true;
        }

        var viewport = Math.Max( 1, motion.Viewport() );
        if ( Math.Abs( distance ) > FarJumpViewports * viewport )
        {
            motion.Apply( target - Math.Sign( distance ) * viewport );
            return false;
        }

        var step = Math.Clamp( distance * share, - MaximumStepViewportShare * viewport, MaximumStepViewportShare * viewport );
        motion.Apply( current + step );
        return false;
    }

    /// <summary>Stops every follower where it is, for example when the panes are rebuilt.</summary>
    internal void StopAll()
    {
        foreach ( var follower in _motions.Keys.ToArray() )
        {
            Stop( follower );
        }
    }
}
