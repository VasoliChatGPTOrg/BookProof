namespace Vipl.BookProof.Core;

/// <summary>
/// Marks the time an owner changes its own state or controls, so the callbacks that change raises can recognise themselves
/// and stay out. Scopes nest by counting: the owner stays suppressed until the outermost scope ends, so an inner scope never
/// re-enables what an outer one suppresses. Each concern keeps its own scope.
/// </summary>
public sealed class SuppressionScope
{
    private int _depth;

    /// <summary>Whether a scope is open.</summary>
    public bool Suppressed => _depth > 0;

    /// <summary>Opens a scope that lasts until the returned value is disposed; disposing it again has no effect.</summary>
    public IDisposable Enter()
    {
        _depth ++;
        return new Scope( this );
    }

    private sealed class Scope( SuppressionScope owner ) : IDisposable
    {
        private SuppressionScope? _owner = owner;

        public void Dispose()
        {
            if ( _owner is null )
                return;
            _owner._depth --;
            _owner = null;
        }
    }
}
