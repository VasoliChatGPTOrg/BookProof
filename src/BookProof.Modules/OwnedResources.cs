namespace Vipl.BookProof.Modules;

/// <summary>
/// What a workspace creates for itself and releases with itself. Each resource is added where it is created, so no cleanup has to name
/// it. The latest is released first, and one that fails keeps no other from its release.
/// </summary>
public sealed class OwnedResources : IDisposable
{
    private readonly Stack<IDisposable> _resources = new();
    private bool _released;

    /// <summary>Takes over a resource and returns it. One that is created after the release is released at once.</summary>
    public T Add<T>( T resource ) where T : IDisposable
    {
        if ( _released )
        {
            resource.Dispose();
        }
        else
        {
            _resources.Push( resource );
        }
        return resource;
    }

    public void Dispose()
    {
        _released = true;
        IDisposable[] resources = [ .. _resources ];
        _resources.Clear();
        WorkspaceLifetime.Release( resources, null );
    }
}
