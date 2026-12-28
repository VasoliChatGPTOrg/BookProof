using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;

namespace Vipl.BookProof.View.TestFixtures;

/// <summary>What a platform reports while a finger taps, slides over or holds a point of a headless window (#573).</summary>
public static class FingerGestures
{
    /// <summary>The moves that the platform reports while a finger drags something, and while it flicks a page.</summary>
    private const int SlowMoves = 30;
    public const int FastMoves = 4;

    /// <summary>More taps than even a busy machine needs until two of them follow each other as fast as a person taps.</summary>
    private const int MostTaps = 20;

    private static readonly TimeSpan LongestHold = TimeSpan.FromSeconds( 30 );

    public static void Tap( Window window, Point point )
    {
        window.TouchEnd( window.TouchBegin( point ), point );
        Settle( window );
    }

    /// <summary>
    /// Taps until the platform takes two taps for one gesture. A failure names each press, because run 2863 failed here once (#675) and neither
    /// repeated nor crowded runs did it again.
    /// </summary>
    public static void DoubleTap( Window window, Point point )
    {
        var taken = false;
        List<string> presses = [];
        window.AddHandler( InputElement.PointerPressedEvent, Press, RoutingStrategies.Tunnel, true );
        window.AddHandler( InputElement.DoubleTappedEvent, Notice, RoutingStrategies.Bubble, true );
        for ( var tap = 0; tap < MostTaps && !taken; tap ++ )
        {
            window.TouchEnd( window.TouchBegin( point ), point );
        }
        window.RemoveHandler( InputElement.PointerPressedEvent, Press );
        window.RemoveHandler( InputElement.DoubleTappedEvent, Notice );
        if ( !taken )
        {
            throw new TimeoutException( $"The platform took no two taps for a double tap at {point}: {string.Join( "; ", presses )}" );
        }
        Settle( window );
        return;

        void Press( object? sender, PointerPressedEventArgs e ) => presses.Add( $"{e.Source?.GetType().Name} count {e.ClickCount} at {e.Timestamp} ms" );

        void Notice( object? sender, TappedEventArgs e ) => taken = true;
    }

    /// <summary>
    /// Moves a finger that touches the window. Such a finger moves at once and is never held, so the platform's clock starts no hold here when a busy machine
    /// reports the first move late.
    /// </summary>
    public static void Slide( Window window, Point from, Vector by, int moves = SlowMoves )
    {
        InputElement? touched = null;
        window.AddHandler( InputElement.PointerPressedEvent, Touch, RoutingStrategies.Tunnel );
        var finger = window.TouchBegin( from );
        window.RemoveHandler( InputElement.PointerPressedEvent, Touch );
        Slide( window, finger, from, by, moves );
        touched?.ClearValue( InputElement.IsHoldingEnabledProperty );
        return;

        void Touch( object? sender, PointerPressedEventArgs e )
        {
            if ( e.Source is not InputElement source || !InputElement.GetIsHoldingEnabled( source ) )
                return;
            touched = source;
            InputElement.SetIsHoldingEnabled( source, false );
        }
    }

    private static void Slide( Window window, IHeadlessTouchPointer finger, Point from, Vector by, int moves )
    {
        for ( var move = 1; move <= moves; move ++ )
        {
            window.TouchMove( finger, from + by * move / moves );
            Dispatcher.UIThread.RunJobs();
        }
        window.TouchEnd( finger, from + by );
        Settle( window );
    }

    /// <summary>Slides two fingers over the window at the same time. The platform reports their moves one after the other.</summary>
    public static void SlideBoth( Window window, ( Point From, Vector By ) first, ( Point From, Vector By ) second, int moves = SlowMoves )
    {
        var fingers = new[] { first, second }.Select( way => ( Pointer: window.TouchBegin( way.From ), Way: way ) ).ToArray();
        for ( var move = 1; move <= moves; move ++ )
        {
            foreach ( var ( finger, way ) in fingers )
            {
                window.TouchMove( finger, way.From + way.By * move / moves );
            }
        }

        foreach ( var ( finger, way ) in fingers )
        {
            window.TouchEnd( finger, way.From + way.By );
        }

        Settle( window );
    }

    /// <summary>Holds a finger still until the platform's time for a hold has passed, and lifts it there or at the end of a slide.</summary>
    public static async Task HoldAsync( Window window, Point point, Vector by = default )
    {
        TaskCompletionSource held = new();
        window.AddHandler( InputElement.PointerPressedEvent, Check, RoutingStrategies.Tunnel );
        window.AddHandler( InputElement.HoldingEvent, Notice, RoutingStrategies.Bubble, true );
        var finger = window.TouchBegin( point );
        await held.Task.WaitAsync( LongestHold );
        window.RemoveHandler( InputElement.PointerPressedEvent, Check );
        window.RemoveHandler( InputElement.HoldingEvent, Notice );
        Settle( window );
        Slide( window, finger, point, by, by == default ? 0 : SlowMoves );
        return;

        void Check( object? sender, PointerPressedEventArgs e )
        {
            if ( e.ClickCount % 2 == 0 )
            {
                held.TrySetException( new InvalidOperationException( "The press follows another one near it so soon that both are a double tap, which starts no hold." ) );
            }
        }

        void Notice( object? sender, HoldingRoutedEventArgs e )
        {
            if ( e.HoldingState == HoldingState.Started )
            {
                held.TrySetResult();
            }
        }
    }

    private static void Settle( Window window )
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
        Dispatcher.UIThread.RunJobs();
    }
}
