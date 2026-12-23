using Vipl.BookProof.Modules;
using Xunit;

namespace Vipl.BookProof.Automation.Tests;

public sealed partial class AutomationSuite
{
    private sealed record Declaration( string Id, string? MissingHandlerReason = null, ContentCommandScope? RequiredContentScope = null ) : ICommandDeclaration;

    private static CommandRegistry<Declaration> Router() => new( () => null, () => [ .. AutomationCommands.Definitions.Select( command => new Declaration( command.Id ) ) ] );
    // #646 and #598 (9a429d0c). Palette order and icons are independent of Plan and Run on the ribbon.
    // #429 adds the reference's "Export report" after them.
    [ Fact( DisplayName = "The original four plan actions and the report bind atomically and retain their palette order" ) ]
    public void RegistersPlanActions()
    {
        Assert.True( AutomationCommands.Definitions is [ ( "automation-dry-run", "AutomationDryRun", "skip" ), ( "automation-apply", "AutomationApply", "apply-next" ), ( "automation-import", "AutomationImport", "download" ), ( "automation-export", "AutomationExport", "upload" ),
            ( "automation-report", "AutomationReport", "export-epub" ) ] );
        var router = Router();
        router.Register( AutomationCommands.Export, TaskDone );
        AutomationCommands commands = new( () => null, () => null, () => false, key => key );
        try
        {
            commands.Register( router, TaskDone, TaskDone, TaskDone, TaskDone, TaskDone );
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
        using SessionScope<EditingSession> view = new( Factory, new() );
        var active = view.Find<AutomationSession>();
        List<string> executed = [];
        AutomationCommands commands = new( () => active, () => "revision", () => false, key => "localized/" + key );
        var router = Router();
        var registered = commands.Register( router,
            () => Run( AutomationCommands.DryRun ),
            () => Run( AutomationCommands.Apply ),
            () => Run( AutomationCommands.Import ),
            () => Run( AutomationCommands.Export ),
            () => Run( AutomationCommands.Report ) );
        Assert.True( registered.SequenceEqual( AutomationCommands.Definitions.Select( command => command.Id ) ) );
        Assert.True( await router.ExecuteAsync( AutomationCommands.Import ) is null );
        Assert.Equal( "localized/AutomationPlanEmpty", await router.ExecuteAsync( AutomationCommands.Export ) );
        active!.Keep( Plan( "scent" ) );
        Assert.True( await router.ExecuteAsync( AutomationCommands.Export ) is null );
        Assert.Equal( "revision", await router.ExecuteAsync( AutomationCommands.DryRun ) );
        Assert.Equal( "revision", await router.ExecuteAsync( AutomationCommands.Apply ) );
        Assert.Equal( "localized/AutomationDryRunFirst", await router.ExecuteAsync( AutomationCommands.Report ) );
        active = null;
        foreach ( var id in registered )
        {
            Assert.Equal( "localized/WorkspaceNotIncluded", await router.ExecuteAsync( id ) );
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
        var session = await RevisionSessionAsync();
        using SessionScope<EditingSession> view = new( Factory, session );
        var active = view.Find<AutomationSession>()!;
        var chosen = false;
        AutomationCommands commands = new( () => active, () => null, () => chosen, key => key );
        var router = Router();
        var applications = 0;
        commands.Register( router, Preview, Apply, Unexpected, Unexpected, Unexpected );
        Assert.Equal( "AutomationPlanEmpty", await router.ExecuteAsync( AutomationCommands.DryRun ) );
        Assert.Equal( "AutomationDryRunFirst", await router.ExecuteAsync( AutomationCommands.Apply ) );
        active.Keep( Plan( "flavour" ) );
        Assert.True( await router.ExecuteAsync( AutomationCommands.DryRun ) is null );
        Assert.Equal( "AutomationNoStageChosen", await router.ExecuteAsync( AutomationCommands.Apply ) );
        Assert.Null( router.Unavailable( AutomationCommands.Report ) );
        chosen = true;
        Assert.True( await router.ExecuteAsync( AutomationCommands.Apply ) is null && applications == 1 );
        active.Keep( Plan( "scent" ) );
        Assert.True( await router.ExecuteAsync( AutomationCommands.Apply ) == "AutomationDryRunFirst" && applications == 1 );
        Assert.Equal( "AutomationDryRunFirst", router.Unavailable( AutomationCommands.Report ) );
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
            Assert.Equal( "AutomationDryRunRunning", router.Unavailable( AutomationCommands.DryRun ) );
            Assert.Equal( "AutomationDryRunRunning", router.Unavailable( AutomationCommands.Apply ) );
            Assert.Equal( "AutomationDryRunRunning", router.Unavailable( AutomationCommands.Report ) );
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
