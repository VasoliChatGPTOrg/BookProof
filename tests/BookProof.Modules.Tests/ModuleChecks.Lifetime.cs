using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Vipl.BookProof.Modules.Tests;

public sealed partial class ModuleChecks
{
    /// <summary>How long a slot may take to reach a waiting job before the check fails instead of hanging.</summary>
    private static readonly TimeSpan SlotWaitLimit = TimeSpan.FromSeconds( 20 );
    // #648 and #667: the ticket contract from 87151af5 moved here from GuiSuite.ShellAndSources.
    [ Fact( DisplayName = "Operation tickets reject late publication and old cleanup cannot cancel a newer request" ) ]
    public void ProtectsCurrentTicket()
    {
        using var owner = new LatestOperation();
        var first = owner.Begin();
        var second = owner.Begin();
        Assert.True( first.Token.IsCancellationRequested && !first.IsCurrent && second.IsCurrent );
        first.Dispose();
        Assert.True( second.IsCurrent && owner.IsRunning );
        second.Dispose();
        Assert.True( !second.IsCurrent && !owner.IsRunning );
        var third = owner.Begin();
        owner.Cancel();
        Assert.True( third is { IsCurrent: false, Token.IsCancellationRequested: true } );
    }

    // #648: Cancel used to clear the callback's request. Replacement could leave two tickets
    // current, and neither the outer cleanup nor the next cancellation reached the new token.
    [ Fact( DisplayName = "A cancellation callback can start the next request without losing ownership" ) ]
    public async Task PreservesCallbackRequest()
    {
        await CheckCallbackRequestAsync( owner =>
        {
            owner.Cancel();
            return Task.CompletedTask;
        } );
        await CheckCallbackRequestAsync( owner =>
        {
            using var interrupted = owner.Begin();
            Assert.True( interrupted is { IsCurrent: false, Token.IsCancellationRequested: true } );
            return Task.CompletedTask;
        } );
    }

    // #648: starting the command body after a cancellation callback superseded it could show a stale dialog.
    [ Fact( DisplayName = "A superseded command never starts its body or cancels its successor" ) ]
    public async Task SkipsSupersededCommand()
    {
        await CheckCallbackRequestAsync( owner => owner.RunAsync( _ => throw new InvalidOperationException( "A stale command started" ) ) );
    }

    // #648: closing a workspace ends its last request and cannot reactivate a disposed coordinator.
    [ Fact( DisplayName = "Disposal cancels the final request and refuses more work" ) ]
    public void StopsOnDisposal()
    {
        using var owner = new LatestOperation();
        using var latest = owner.Begin();
        owner.Dispose();
        Assert.True( latest.Token.IsCancellationRequested && !latest.IsCurrent && !owner.IsRunning );
        Assert.True( Throws<ObjectDisposedException>( () => owner.Begin() ) );
    }

    // #648: callback failures must be observable and cannot strand a request without a ticket.
    [ Fact( DisplayName = "A failing cancellation callback leaves the coordinator usable" ) ]
    public void SurvivesFailedCancellation()
    {
        using var owner = new LatestOperation();
        using var first = owner.Begin();
        using var registration = first.Token.Register( () => throw new InvalidOperationException( "Fixture" ) );
        Assert.True( Throws<AggregateException>( () => owner.Begin() ) );
        Assert.True( first.Token.IsCancellationRequested && !owner.IsRunning );
        using var next = owner.Begin();
        Assert.True( next.IsCurrent );
    }

    // #645: the host owns the configuration separately from DI. Close it once, after every service
    // has had its chance to read settings during shutdown, even if the host closes twice.
    [ Fact( DisplayName = "Workspace disposal releases services before configuration and is idempotent" ) ]
    public void DisposesServicesFirst()
    {
        List<string> events = [];
        var configuration = new TestStartup( "configuration", events );
        var owner = WorkspaceLifetime.Create( configuration, () => StartWorkspace( events ), ( _, lifetime ) => lifetime );
        Assert.True( events.SequenceEqual( [ "start reader" ] ) );
        owner.Dispose();
        owner.Dispose();
        Assert.True( events.SequenceEqual( [ "start reader", "dispose reader", "dispose configuration" ] ) );
    }

    // #645: configuration ownership starts before registering the first module. A failed build never
    // hands out a lifetime, and the original exception must reach the host unwrapped.
    [ Fact( DisplayName = "Failed workspace registration releases configuration without activating the host" ) ]
    public void ReleasesFailedRegistration()
    {
        List<string> events = [];
        var configuration = new TestStartup( "configuration", events );
        const string failure = "registration failed";
        Assert.True( Throws<InvalidOperationException>( () => WorkspaceLifetime.Create( configuration, () => throw new InvalidOperationException( failure ), ( _, lifetime ) => lifetime ), failure ) );
        Assert.True( events.SequenceEqual( [ "dispose configuration" ] ) );
    }

    // #645: a finally block disposing the configuration used to hide DI disposal failure during
    // rollback. Keep all three diagnostics in the order in which the failures occurred.
    [ Fact( DisplayName = "Host activation failure retains both service and configuration rollback failures" ) ]
    public void PreservesRollbackErrors()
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
            Assert.True( ReferenceEquals( error.InnerExceptions[ 0 ], activation ) && error.InnerExceptions.Skip( 1 ).Select( cause => cause.Message ).SequenceEqual( events.Skip( 1 ) ) && events.SequenceEqual( [ "start reader", "dispose reader", "dispose configuration" ] ) );
            return;
        }

        Assert.Fail( "Activation returned a workspace after failure" );
    }

    // #581 (TD-28). A workspace creates an owner when a feature is first used, so its cleanup cannot name them all. Each ends once with
    // the workspace, the latest first, also when another one fails and when it is created after the end.
    [ Fact( DisplayName = "Owned resources end once with their workspace, the latest first, even after a failure or when created late" ) ]
    public void ReleasesOwnedResources()
    {
        List<string> events = [];
        OwnedResources owned = new();
        TestStartup first = new( "first", events );
        Assert.Same( first, owned.Add( first ) );
        owned.Add( new TestStartup( "second", events, failDisposal: true ) );
        owned.Add( new TestStartup( "third", events ) );
        Assert.Equal( "dispose second", Assert.Throws<InvalidOperationException>( owned.Dispose ).Message );
        owned.Dispose();
        owned.Add( new TestStartup( "late", events ) );
        Assert.Equal( [ "dispose third", "dispose second", "dispose first", "dispose late" ], events );
    }

    // #484 (4303454a): slots retired while jobs hold them stay usable for those jobs and refuse new ones. The check
    // moved here from GuiSuite.WindowDisposal with the slots (#649); it waits on the tasks instead of pumping a UI thread.
    [ Fact( DisplayName = "Worker slots retired while jobs hold them let those jobs finish, hand a waiting slot on and refuse new jobs" ) ]
    public async Task RetiresBusySlots()
    {
        var slots = new WorkerSlots( 1 );
        var token = TestContext.Current.CancellationToken;
        var first = await slots.EnterAsync( token ).WaitAsync( SlotWaitLimit, token );
        var waiting = slots.EnterAsync( token );
        Assert.False( waiting.IsCompleted, "A second job entered a single slot." );
        slots.Dispose();
        Assert.True( slots.Retired );
        first.Dispose();
        var next = await waiting.WaitAsync( SlotWaitLimit, token );
        next.Dispose();
        next.Dispose();
        await Assert.ThrowsAnyAsync<ObjectDisposedException>( () => slots.EnterAsync( token ) );
    }

    private static async Task CheckCallbackRequestAsync( Func<LatestOperation, Task> supersede )
    {
        using var owner = new LatestOperation();
        using var first = owner.Begin();
        LatestOperation.Ticket latest = default;
        await using var registration = first.Token.Register( () => latest = owner.Begin() );
        await supersede( owner );
        Assert.True( first is { IsCurrent: false, Token.IsCancellationRequested: true } );
        Assert.True( latest.IsCurrent && owner.IsRunning );
        owner.Cancel();
        Assert.True( latest is { IsCurrent: false, Token.IsCancellationRequested: true } && !owner.IsRunning );
    }

    private static ServiceProvider StartWorkspace( List<string> events, bool failDisposal = false )
    {
        var services = new ServiceCollection();
        services.AddSingleton<IModuleStartup>( _ => new TestStartup( "reader", events, failDisposal: failDisposal ) );
        return ModuleComposition.Build( services, [] );
    }
}
