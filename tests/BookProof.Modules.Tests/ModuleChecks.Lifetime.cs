using Microsoft.Extensions.DependencyInjection;

namespace Vipl.BookProof.Modules.Tests;

internal static partial class ModuleChecks
{
    /// <summary>How long a slot may take to reach a waiting job before the check fails instead of hanging.</summary>
    private static readonly TimeSpan SlotWaitLimit = TimeSpan.FromSeconds( 20 );

    private static void LifetimeChecks( Action<string, Action> test )
    {
        // #648 and #667: the ticket contract from 87151af5 moved here from GuiSuite.ShellAndSources.
        test( "Operation tickets reject late publication and old cleanup cannot cancel a newer request",
            () =>
            {
                using var owner = new LatestOperation();
                var first = owner.Begin();
                var second = owner.Begin();
                Check( first.Token.IsCancellationRequested && !first.IsCurrent && second.IsCurrent );
                first.Dispose();
                Check( second.IsCurrent && owner.IsRunning );
                second.Dispose();
                Check( !second.IsCurrent && !owner.IsRunning );
                var third = owner.Begin();
                owner.Cancel();
                Check( third is { IsCurrent: false, Token.IsCancellationRequested: true } );
            } );

        // #648: Cancel used to clear the callback's request. Replacement could leave two tickets
        // current, and neither the outer cleanup nor the next cancellation reached the new token.
        test( "A cancellation callback can start the next request without losing ownership",
            () =>
            {
                CheckCallbackRequest( owner => owner.Cancel() );
                CheckCallbackRequest( owner =>
                {
                    using var interrupted = owner.Begin();
                    Check( interrupted is { IsCurrent: false, Token.IsCancellationRequested: true } );
                } );
            } );

        // #648: starting the command body after a cancellation callback superseded it could show a stale dialog.
        test( "A superseded command never starts its body or cancels its successor",
            () => CheckCallbackRequest( owner =>
                owner.RunAsync( _ => throw new InvalidOperationException( "A stale command started" ) ).GetAwaiter().GetResult() ) );

        // #648: closing a workspace ends its last request and cannot reactivate a disposed coordinator.
        test( "Disposal cancels the final request and refuses more work",
            () =>
            {
                using var owner = new LatestOperation();
                using var latest = owner.Begin();
                owner.Dispose();
                Check( latest.Token.IsCancellationRequested && !latest.IsCurrent && !owner.IsRunning );
                Check( Throws<ObjectDisposedException>( () => owner.Begin() ) );
            } );

        // #648: callback failures must be observable and cannot strand a request without a ticket.
        test( "A failing cancellation callback leaves the coordinator usable",
            () =>
            {
                using var owner = new LatestOperation();
                using var first = owner.Begin();
                using var registration = first.Token.Register( () => throw new InvalidOperationException( "Fixture" ) );
                Check( Throws<AggregateException>( () => owner.Begin() ) );
                Check( first.Token.IsCancellationRequested && !owner.IsRunning );
                using var next = owner.Begin();
                Check( next.IsCurrent );
            } );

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

        // #484 (4303454a): slots retired while jobs hold them stay usable for those jobs and refuse new ones. The check
        // moved here from GuiSuite.WindowDisposal with the slots (#649); it waits on the tasks instead of pumping a UI thread.
        test( "Worker slots retired while jobs hold them let those jobs finish, hand a waiting slot on and refuse new jobs",
            () =>
            {
                var slots = new WorkerSlots( 1 );
                var first = slots.EnterAsync( CancellationToken.None );
                Check( first.Wait( SlotWaitLimit ) );
                var waiting = slots.EnterAsync( CancellationToken.None );
                Check( !waiting.IsCompleted, "A second job entered a single slot." );
                slots.Dispose();
                Check( slots.Retired );
                first.Result.Dispose();
                Check( waiting.Wait( SlotWaitLimit ) );
                waiting.Result.Dispose();
                waiting.Result.Dispose();
                var refused = false;
                try
                {
                    slots.EnterAsync( CancellationToken.None ).GetAwaiter().GetResult();
                }
                catch ( ObjectDisposedException )
                {
                    refused = true;
                }

                Check( refused, "Retired slots accepted a new job." );
            } );
    }

    private static void CheckCallbackRequest( Action<LatestOperation> supersede )
    {
        using var owner = new LatestOperation();
        using var first = owner.Begin();
        LatestOperation.Ticket latest = default;
        using var registration = first.Token.Register( () => latest = owner.Begin() );
        supersede( owner );
        Check( first is { IsCurrent: false, Token.IsCancellationRequested: true } );
        Check( latest.IsCurrent && owner.IsRunning );
        owner.Cancel();
        Check( latest is { IsCurrent: false, Token.IsCancellationRequested: true } && !owner.IsRunning );
    }

    private static ServiceProvider StartWorkspace( List<string> events, bool failDisposal = false )
    {
        var services = new ServiceCollection();
        services.AddSingleton<IModuleStartup>( _ => new TestStartup( "reader", events, failDisposal: failDisposal ) );
        return ModuleComposition.Build( services, [] );
    }
}
