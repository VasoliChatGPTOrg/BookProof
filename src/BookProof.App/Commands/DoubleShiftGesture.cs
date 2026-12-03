using Avalonia.Input;

namespace Vipl.BookProof.App.Commands;

/// <summary>
/// Recognizes two Shift taps in a row: each tap presses and releases Shift without another key, and the second tap ends within
/// the interval after the first. Holding Shift for a capital letter or a selection never counts as a tap.
/// </summary>
internal sealed class DoubleShiftGesture( TimeSpan interval )
{
    private TimeSpan? _lastTap;
    private bool _shiftDown, _interrupted;

    private static bool IsShift( Key key ) => key is Key.LeftShift or Key.RightShift;

    internal void KeyDown( Key key )
    {
        if ( !IsShift( key ) )
        {
            _interrupted = true;
            _lastTap = null;
            return;
        }

        if ( !_shiftDown )
        {
            _shiftDown = true;
            _interrupted = false;
        }
    }

    /// <summary>True when this Shift release completes the second tap.</summary>
    internal bool KeyUp( Key key, TimeSpan now )
    {
        if ( !IsShift( key ) || !_shiftDown )
            return false;
        _shiftDown = false;
        if ( _interrupted )
        {
            _lastTap = null;
            return false;
        }

        if ( _lastTap is { } previous && now - previous <= interval )
        {
            _lastTap = null;
            return true;
        }

        _lastTap = now;
        return false;
    }
}
