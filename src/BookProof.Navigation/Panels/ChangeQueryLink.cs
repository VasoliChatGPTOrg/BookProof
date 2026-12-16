using Vipl.BookProof.Ribbon;

namespace Vipl.BookProof.Navigation;

/// <summary>Synchronizes Find with the change filter without replaying synchronous or queued text events.</summary>
public sealed class ChangeQueryLink
{
    private readonly SuppressionScope _applying = new();
    private string? _lastQuery;

    public void Reset() => _lastQuery = null;

    public void Apply( string query, Action<string> filter )
    {
        _lastQuery = query;
        using ( _applying.Enter() )
        {
            filter( query );
        }
    }

    public bool Accept( FindScope scope, string text )
    {
        if ( scope != FindScope.Changes || _applying.Suppressed || text == _lastQuery )
            return false;
        _lastQuery = text;
        return true;
    }
}
