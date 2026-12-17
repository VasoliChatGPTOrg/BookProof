using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.Core;
using Vipl.BookProof.Modules;
using Xunit;

namespace Vipl.BookProof.Automation.Tests;

public sealed partial class AutomationSuite
{
    private sealed record Declaration( string Id, string? MissingHandlerReason = null, ContentCommandScope? RequiredContentScope = null ) : ICommandDeclaration;

    private static CommandRegistry<Declaration> Router() => new( () => null, () => [ .. AutomationCommands.Definitions.Select( command => new Declaration( command.Id ) ) ] );
    // #646 and #598 (9a429d0c). Palette order and icons are independent of Plan and Run on the ribbon.
    [ Fact( DisplayName = "The original four plan actions bind atomically and retain their palette order" ) ]
    public void RegistersPlanActions()
    {
        Assert.True( AutomationCommands.Definitions is [ ( "automation-dry-run", "AutomationDryRun", "skip" ), ( "automation-apply", "AutomationApply", "apply-next" ), ( "automation-import", "AutomationImport", "download" ), ( "automation-export", "AutomationExport", "upload" ) ] );
        var router = Router();
        router.Register( AutomationCommands.Export, TaskDone );
        AutomationCommands commands = new( () => null, () => null, () => false, key => key );
        try
        {
            commands.Register( router, TaskDone, TaskDone, TaskDone, TaskDone );
            Assert.Fail( "Accepted a second export handler" );
        }
        catch ( InvalidOperationException )
        {
            Assert.True( router.HasHandler( AutomationCommands.Export ) && !router.HasHandler( AutomationCommands.Import ) );
            Assert.True( !router.HasHandler( AutomationCommands.DryRun ) && !router.HasHandler( AutomationCommands.Apply ) );
        }

        return;
        static Task TaskDone() => Task.CompletedTask;
    }

    // #646 and #648. Commands use the active view at execution time, even while their layout is absent.
    [ Fact( DisplayName = "Import and export need no revision and a missing view cannot run any action" ) ]
    public async Task AllowsFileCommandsWithoutRevision()
    {
        await using var provider = ModuleComposition.Build( new ServiceCollection(), [ new AutomationModule() ] );
        var factory = provider.GetRequiredService<IServiceScopeFactory>();
        using SessionScope<EditingSession> view = new( factory, new() );
        var active = view.Find<AutomationSession>();
        List<string> executed = [];
        AutomationCommands commands = new( () => active, () => "revision", () => false, key => "localized/" + key );
        var router = Router();
        var registered = commands.Register( router,
            () => Run( AutomationCommands.DryRun ),
            () => Run( AutomationCommands.Apply ),
            () => Run( AutomationCommands.Import ),
            () => Run( AutomationCommands.Export ) );
        Assert.True( registered.SequenceEqual( AutomationCommands.Definitions.Select( command => command.Id ) ) );
        Assert.True( await router.ExecuteAsync( AutomationCommands.Import ) is null );
        Assert.True( await router.ExecuteAsync( AutomationCommands.Export ) == "localized/AutomationPlanEmpty" );
        active!.Keep( Plan( "scent" ) );
        Assert.True( await router.ExecuteAsync( AutomationCommands.Export ) is null );
        Assert.True( await router.ExecuteAsync( AutomationCommands.DryRun ) == "revision" );
        Assert.True( await router.ExecuteAsync( AutomationCommands.Apply ) == "revision" );
        active = null;
        foreach ( var id in registered )
        {
            Assert.True( await router.ExecuteAsync( id ) == "localized/WorkspaceNotIncluded" );
        }

        Assert.True( executed is [ AutomationCommands.Import, AutomationCommands.Export ] );
        return;
        Task Run( string name )
        {
            executed.Add( name );
            return Task.CompletedTask;
        }
    }

    // #646 and #598 (3a186129). Preview is primary, but only a finished run and selected stages permit Apply.
    [ Fact( DisplayName = "The router rechecks the running state and selection without re-registering the plan" ) ]
    public async Task RechecksPlanState()
    {
        await using var provider = ModuleComposition.Build( new ServiceCollection(), [ new AutomationModule() ] );
        var factory = provider.GetRequiredService<IServiceScopeFactory>();
        EditingSession session = new();
        session.SetBook( BookSide.Revision, await Book.LoadAsync( Path.Combine( AppContext.BaseDirectory, "Samples", "revision.epub" ), ct: TestContext.Current.CancellationToken ) );
        using SessionScope<EditingSession> view = new( factory, session );
        var active = view.Find<AutomationSession>()!;
        var chosen = false;
        AutomationCommands commands = new( () => active, () => null, () => chosen, key => key );
        var router = Router();
        var applications = 0;
        commands.Register( router, Preview, Apply, Unexpected, Unexpected );
        Assert.True( await router.ExecuteAsync( AutomationCommands.DryRun ) == "AutomationPlanEmpty" );
        Assert.True( await router.ExecuteAsync( AutomationCommands.Apply ) == "AutomationDryRunFirst" );
        active.Keep( Plan( "flavour" ) );
        Assert.True( await router.ExecuteAsync( AutomationCommands.DryRun ) is null );
        Assert.True( await router.ExecuteAsync( AutomationCommands.Apply ) == "AutomationNoStageChosen" );
        chosen = true;
        Assert.True( await router.ExecuteAsync( AutomationCommands.Apply ) is null && applications == 1 );
        active.Keep( Plan( "scent" ) );
        Assert.True( await router.ExecuteAsync( AutomationCommands.Apply ) == "AutomationDryRunFirst" && applications == 1 );
        return;
        async Task Preview()
        {
            var result = await active.PreviewAsync( Started, _ =>
            {
            } );
            Assert.True( result is { Refusal: null } );
        }

        void Started()
        {
            Assert.True( router.Unavailable( AutomationCommands.DryRun ) == "AutomationDryRunRunning" );
            Assert.True( router.Unavailable( AutomationCommands.Apply ) == "AutomationDryRunRunning" );
            Assert.True( router.Unavailable( AutomationCommands.Export ) is null );
        }

        Task Apply()
        {
            applications ++;
            return Task.CompletedTask;
        }

        static Task Unexpected() => throw new InvalidOperationException( "Unexpected file operation" );
    }
}
