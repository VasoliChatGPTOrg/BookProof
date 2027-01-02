using System.Diagnostics;
using Avalonia.Threading;

namespace Vipl.BookProof.UI.Controls;

/// <summary>
/// Moves synchronized followers smoothly toward targets that may change while they move. Each frame closes a share of the
/// remaining distance, so a follower accelerates toward a new target and slows down as it arrives; no frame moves it more
/// than a share of its viewport, a far target is approached from one viewport away so long jumps do not crawl, and the
/// target is read again every frame, so layout that changes under the motion still ends exactly on it. Every motion belongs to
/// the operation whose token started it: once that token is cancelled the follower stays where it is and no later frame moves it.
/// </summary>
public sealed class SyncScrollAnimator
{
    /// <summary>The remaining distance shrinks by e every this many milliseconds.</summary>
    private const double TimeConstantMilliseconds = 70;

    /// <summary>No frame moves a follower more than this share of its viewport height.</summary>
    public const double MaximumStepViewportShare = .35;

    /// <summary>A target farther than this many viewports is approached from one viewport away.</summary>
    private const double FarJumpViewports = 3;

    /// <summary>A follower this close to its target, in device-independent pixels, lands on it.</summary>
    private const double SettledDistance = .5;

    private static readonly TimeSpan FrameInterval = TimeSpan.FromMilliseconds( 16 );

    private sealed class Motion( Func<double> current, Action<double> apply, Func<double?> target, Func<double> viewport, CancellationToken operation )
    {
        internal CancellationToken Operation { get; } = operation;
        internal Func<double> Current { get; set; } = current;
        internal Action<double> Apply { get; set; } = apply;
        internal Func<double?> Target { get; set; } = target;
        internal Func<double> Viewport { get; set; } = viewport;
        internal TaskCompletionSource Arrived { get; } = new( TaskCreationOptions.RunContinuationsAsynchronously );
    }

    private readonly Dictionary<object, Motion> _motions = [];
    private readonly Stopwatch _clock = new();
    private bool _running;

    /// <summary>
    /// Moves a follower toward the target its function reports for <paramref name="operation"/>, or retargets the motion the
    /// same operation is running without a jump. A motion of an earlier operation ends where the follower is, and the new one
    /// starts from there. The task completes when the follower lands on the target or stops for another reason, and is
    /// cancelled when <paramref name="operation"/> is.
    /// </summary>
    public Task MoveAsync( object follower, Func<double> current, Action<double> apply, Func<double?> target, Func<double> viewport, CancellationToken operation )
    {
        if ( operation.IsCancellationRequested )
            return Task.FromCanceled( operation );
        if ( _motions.TryGetValue( follower, out var running ) )
        {
            if ( running.Operation == operation )
            {
                running.Current = current;
                running.Apply = apply;
                running.Target = target;
                running.Viewport = viewport;
                return running.Arrived.Task;
            }

            End( follower, running );
        }

        var motion = new Motion( current, apply, target, viewport, operation );
        _motions[ follower ] = motion;
        // #675. A newer reading can cancel this operation before the dispatcher delivers a timer frame.
        // Advance this follower only. Layout may still need a frame to supply a target after a rebuild.
        try
        {
            Step( motion, FrameShare( FrameInterval.TotalMilliseconds ) );
        }
        catch
        {
            Stop( follower );
            throw;
        }
        if ( _running || _motions.Count == 0 )
            return motion.Arrived.Task;
        _running = true;
        _ = RunFramesAsync();
        return motion.Arrived.Task;
    }

    /// <summary>Stops a follower where it is, for example when the reader takes it over.</summary>
    public void Stop( object follower )
    {
        if ( _motions.TryGetValue( follower, out var motion ) )
        {
            End( follower, motion );
        }
    }

    /// <summary>Ends a follower's motion where it is; the motion of a cancelled operation reports that cancellation.</summary>
    private void End( object follower, Motion motion )
    {
        _motions.Remove( follower );
        if ( motion.Operation.IsCancellationRequested )
        {
            motion.Arrived.TrySetCanceled( motion.Operation );
        }
        else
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

    private static double FrameShare( double milliseconds ) => 1 - Math.Exp( - milliseconds / TimeConstantMilliseconds );

    private void Frame()
    {
        var elapsed = Math.Max( FrameInterval.TotalMilliseconds, _clock.Elapsed.TotalMilliseconds );
        _clock.Restart();
        var share = FrameShare( elapsed );
        foreach ( var ( follower, motion ) in _motions.ToArray() )
        {
            if ( Step( motion, share ) && ReferenceEquals( _motions.GetValueOrDefault( follower ), motion ) )
            {
                End( follower, motion );
            }
        }
    }

    /// <summary>Moves a follower one frame and reports whether it arrived, lost its target or its operation ended.</summary>
    private static bool Step( Motion motion, double share )
    {
        if ( motion.Operation.IsCancellationRequested || motion.Target() is not { } target )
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
    public void StopAll()
    {
        foreach ( var follower in _motions.Keys.ToArray() )
        {
            Stop( follower );
        }
    }
}
