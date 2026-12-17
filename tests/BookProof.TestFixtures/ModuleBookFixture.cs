namespace Vipl.BookProof.TestFixtures;

/// <summary>#667. xUnit owns a fresh instance per case. Only tests using the module start its services.</summary>
public abstract class ModuleBookFixture<TProvider>( Func<TProvider> start ) : BookFixtureSuite, IAsyncDisposable
    where TProvider : class, IAsyncDisposable
{
    private TProvider? _services;

    protected TProvider Services => _services ??= start();

    public async ValueTask DisposeAsync()
    {
        if ( _services != null )
        {
            await _services.DisposeAsync().ConfigureAwait( false );
            _services = null;
        }
        GC.SuppressFinalize( this );
    }
}
