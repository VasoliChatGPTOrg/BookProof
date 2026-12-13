using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.Core;
using Vipl.BookProof.Modules;

namespace Vipl.BookProof.Automation.Tests;

internal sealed partial class AutomationSuite
{
    private sealed record Declaration( string Id, string? MissingHandlerReason = null, ContentCommandScope? RequiredContentScope = null ) : ICommandDeclaration;

    private static CommandRegistry<Declaration> Router() => new( () => null,
        () => [ .. AutomationCommands.Definitions.Select( command => new Declaration( command.Id ) ) ] );

    private async Task CommandChecks( IServiceScopeFactory factory )
    {
        // #646 and #598 (9a429d0c). Palette order and icons are independent of Plan and Run on the ribbon.
        await Test( "The original four plan actions bind atomically and retain their palette order",
            () =>
        {
            Check( AutomationCommands.Definitions is [
                ( "automation-dry-run", "AutomationDryRun", "skip" ),
                ( "automation-apply", "AutomationApply", "apply-next" ),
                ( "automation-import", "AutomationImport", "download" ),
                ( "automation-export", "AutomationExport", "upload" )
            ] );

            var router = Router();
            router.Register( AutomationCommands.Export, TaskDone );
            AutomationCommands commands = new( () => null, () => null, () => false, key => key );
            try
            {
                commands.Register( router, TaskDone, TaskDone, TaskDone, TaskDone );
                Check( false, "Accepted a second export handler" );
            }
            catch ( InvalidOperationException )
            {
                Check( router.HasHandler( AutomationCommands.Export ) && !router.HasHandler( AutomationCommands.Import ) );
                Check( !router.HasHandler( AutomationCommands.DryRun ) && !router.HasHandler( AutomationCommands.Apply ) );
            }
            return Task.CompletedTask;

            static Task TaskDone() => Task.CompletedTask;
        } );

        // #646 and #648. Commands use the active view at execution time, even while their layout is absent.
        await Test( "Import and export need no revision and a missing view cannot run any action",
            async () =>
        {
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
            Check( registered.SequenceEqual( AutomationCommands.Definitions.Select( command => command.Id ) ) );
            Check( await router.ExecuteAsync( AutomationCommands.Import ) is null );
            Check( await router.ExecuteAsync( AutomationCommands.Export ) == "localized/AutomationPlanEmpty" );
            active!.Keep( Plan( "scent" ) );
            Check( await router.ExecuteAsync( AutomationCommands.Export ) is null );
            Check( await router.ExecuteAsync( AutomationCommands.DryRun ) == "revision" );
            Check( await router.ExecuteAsync( AutomationCommands.Apply ) == "revision" );
            active = null;
            foreach ( var id in registered )
            {
                Check( await router.ExecuteAsync( id ) == "localized/WorkspaceNotIncluded" );
            }
            Check( executed is [ AutomationCommands.Import, AutomationCommands.Export ] );
            return;

            Task Run( string name )
            {
                executed.Add( name );
                return Task.CompletedTask;
            }
        } );

        // #646 and #598 (3a186129). Preview is primary, but only a finished run and selected stages permit Apply.
        await Test( "The router rechecks the running state and selection without re-registering the plan",
            async () =>
        {
            EditingSession session = new();
            session.SetBook( BookSide.Revision, await Book.LoadAsync( Path.Combine( AppContext.BaseDirectory, "Samples", "revision.epub" ) ) );
            using SessionScope<EditingSession> view = new( factory, session );
            var active = view.Find<AutomationSession>()!;
            var chosen = false;
            AutomationCommands commands = new( () => active, () => null, () => chosen, key => key );
            var router = Router();
            var applications = 0;
            commands.Register( router, Preview, Apply, Unexpected, Unexpected );
            Check( await router.ExecuteAsync( AutomationCommands.DryRun ) == "AutomationPlanEmpty" );
            Check( await router.ExecuteAsync( AutomationCommands.Apply ) == "AutomationDryRunFirst" );
            active.Keep( Plan( "flavour" ) );
            Check( await router.ExecuteAsync( AutomationCommands.DryRun ) is null );
            Check( await router.ExecuteAsync( AutomationCommands.Apply ) == "AutomationNoStageChosen" );
            chosen = true;
            Check( await router.ExecuteAsync( AutomationCommands.Apply ) is null && applications == 1 );
            active.Keep( Plan( "scent" ) );
            Check( await router.ExecuteAsync( AutomationCommands.Apply ) == "AutomationDryRunFirst" && applications == 1 );
            return;

            async Task Preview()
            {
                var result = await active.PreviewAsync( Started, _ =>
                {
                } );
                Check( result is { Refusal: null } );
            }

            void Started()
            {
                Check( router.Unavailable( AutomationCommands.DryRun ) == "AutomationDryRunRunning" );
                Check( router.Unavailable( AutomationCommands.Apply ) == "AutomationDryRunRunning" );
                Check( router.Unavailable( AutomationCommands.Export ) is null );
            }

            Task Apply()
            {
                applications ++;
                return Task.CompletedTask;
            }

            static Task Unexpected() => throw new InvalidOperationException( "Unexpected file operation" );
        } );
    }
}
