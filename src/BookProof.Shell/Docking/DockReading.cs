using Vipl.BookProof.Core;

namespace Vipl.BookProof.Shell.Docking;

/// <summary>Keep a single reading snapshot across a dock gesture, including nested layout changes.</summary>
public sealed class DockReading( SuppressionScope restoring, Func<bool> canCapture, Action capture, Action arrange, Action restore ) : IDisposable
{
    private IDisposable? _gesture;

    public void Begin()
    {
        if ( _gesture is not null || !canCapture() )
            return;
        capture();
        _gesture = restoring.Enter();
    }

    public void End()
    {
        if ( _gesture is null )
            return;
        try
        {
            arrange();
            restore();
        }
        finally
        {
            Release();
        }
    }

    private void Release()
    {
        _gesture?.Dispose();
        _gesture = null;
    }

    public void Dispose() => Release();
}
