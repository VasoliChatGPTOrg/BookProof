using System.Runtime.ExceptionServices;
using Microsoft.Extensions.DependencyInjection;

namespace Vipl.BookProof.Modules;

/// <summary>Owns one workspace's module container and the configuration that must outlive its services.</summary>
public sealed class WorkspaceLifetime : IDisposable
{
    private IDisposable? _configuration;
    private ServiceProvider? _provider;

    private WorkspaceLifetime( IDisposable configuration ) => _configuration = configuration;

    /// <summary>Transfers ownership of the configuration before registration. The host keeps the lifetime after activation.</summary>
    public static T Create<T>( IDisposable configuration, Func<ServiceProvider> build, Func<ServiceProvider, WorkspaceLifetime, T> activate )
    {
        ArgumentNullException.ThrowIfNull( configuration );
        WorkspaceLifetime lifetime = new( configuration );
        try
        {
            lifetime._provider = build();
            return activate( lifetime._provider, lifetime );
        }
        catch ( Exception startupFailure )
        {
            lifetime.Close( startupFailure );
            throw;
        }
    }

    public void Dispose() => Close( null );

    private void Close( Exception? startupFailure )
    {
        if ( Interlocked.Exchange( ref _configuration, null ) is { } configuration )
        {
            Release( _provider, configuration, startupFailure );
        }
    }

    /// <summary>Attempt each cleanup in order. A rollback error never hides the original failure.</summary>
    internal static void Release( IDisposable? provider, IDisposable? configuration, Exception? startupFailure )
    {
        List<Exception>? failures = null;
        TryDispose( provider );
        TryDispose( configuration );
        if ( failures is null )
            return;
        if ( startupFailure is not null )
        {
            failures.Insert( 0, startupFailure );
        }
        if ( failures.Count == 1 )
        {
            ExceptionDispatchInfo.Throw( failures[ 0 ] );
        }
        throw new AggregateException( failures );

        void TryDispose( IDisposable? resource )
        {
            try
            {
                resource?.Dispose();
            }
            catch ( Exception error )
            {
                ( failures ??= [] ).Add( error );
            }
        }
    }
}
