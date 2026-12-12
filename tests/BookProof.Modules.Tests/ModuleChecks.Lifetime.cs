using Microsoft.Extensions.DependencyInjection;

namespace Vipl.BookProof.Modules.Tests;

internal static partial class ModuleChecks
{
    private static void LifetimeChecks( Action<string, Action> test )
    {
        // #645: the host owns the configuration separately from DI. Close it once, after every service
        // has had its chance to read settings during shutdown, even if the host closes twice.
        test( "Workspace disposal releases services before configuration and is idempotent",
            () =>
            {
                List<string> events = [];
                var configuration = new TestStartup( "configuration", events );
                var owner = WorkspaceLifetime.Create( configuration, () => StartWorkspace( events ), ( _, lifetime ) => lifetime );
                Check( events.SequenceEqual( [ "start reader" ] ) );
                owner.Dispose();
                owner.Dispose();
                Check( events.SequenceEqual( [ "start reader", "dispose reader", "dispose configuration" ] ) );
            } );

        // #645: configuration ownership starts before registering the first module. A failed build never
        // hands out a lifetime, and the original exception must reach the host unwrapped.
        test( "Failed workspace registration releases configuration without activating the host",
            () =>
            {
                List<string> events = [];
                var configuration = new TestStartup( "configuration", events );
                const string failure = "registration failed";
                Check( Throws<InvalidOperationException>( () => WorkspaceLifetime.Create( configuration,
                    () => throw new InvalidOperationException( failure ), ( _, lifetime ) => lifetime ), failure ) );
                Check( events.SequenceEqual( [ "dispose configuration" ] ) );
            } );

        // #645: a finally block disposing the configuration used to hide DI disposal failure during
        // rollback. Keep all three diagnostics in the order in which the failures occurred.
        test( "Host activation failure retains both service and configuration rollback failures",
            () =>
            {
                List<string> events = [];
                var configuration = new TestStartup( "configuration", events, failDisposal: true );
                var activation = new InvalidOperationException( "host activation" );
                try
                {
                    WorkspaceLifetime.Create<object>( configuration, () => StartWorkspace( events, failDisposal: true ), ( _, _ ) => throw activation );
                }
                catch ( AggregateException error )
                {
                    Check( ReferenceEquals( error.InnerExceptions[ 0 ], activation ) &&
                           error.InnerExceptions.Skip( 1 ).Select( cause => cause.Message ).SequenceEqual( events.Skip( 1 ) ) &&
                           events.SequenceEqual( [ "start reader", "dispose reader", "dispose configuration" ] ) );
                    return;
                }
                Check( false, "Activation returned a workspace after failure" );
            } );
    }

    private static ServiceProvider StartWorkspace( List<string> events, bool failDisposal = false )
    {
        var services = new ServiceCollection();
        services.AddSingleton<IModuleStartup>( _ => new TestStartup( "reader", events, failDisposal: failDisposal ) );
        return ModuleComposition.Build( services, [] );
    }
}
