using Vipl.BookProof.Automation.Localization;
using Vipl.BookProof.Core.Localization;
using Vipl.BookProof.Modules;
using Vipl.BookProof.Preparation;
using Vipl.BookProof.Preparation.Localization;
using Xunit;

namespace Vipl.BookProof.Automation.Tests;

public sealed partial class AutomationSuite
{
    private static CommandRegistry<Declaration> StageRouter() =>
        new( () => null, () => [ .. AutomationStageCommands.Definitions.Select( command => new Declaration( command.Id ) ) ] );

    /// <summary>A view that shows the plan with its first stage chosen.</summary>
    private static ( AutomationSession Active, CommandRegistry<Declaration> Router ) OpenPlan( SessionScope<EditingSession> view, AutomationPlan plan )
    {
        var active = view.Find<AutomationSession>()!;
        active.Keep( plan );
        var router = StageRouter();
        new AutomationStageCommands( () => active, () => 0, () => null, key => key ).Register( router, _ => Task.CompletedTask );
        return ( active, router );
    }

    // #709 and #598. The V18 Automation page adds, edits, orders and removes rules. The panel and the page share one policy,
    // so an edit is refused with the same reason wherever it was started.
    [ Fact( DisplayName = "Stage commands follow the plan, the chosen stage and the revision" ) ]
    public async Task ExplainsStageCommands()
    {
        using SessionScope<EditingSession> view = new( Factory, new() );
        var active = view.Find<AutomationSession>();
        var chosen = - 1;
        string? revision = null;
        List<string> executed = [];
        var router = StageRouter();
        var registered = new AutomationStageCommands( () => active, () => chosen, () => revision, key => key ).Register( router, Run );
        // Saved shortcuts and workspaces name these commands, so the names stay.
        Assert.Equal( [
            "automation-add-text", "automation-add-css", "automation-add-html", "automation-add-move", "automation-edit",
            "automation-move-up", "automation-move-down", "automation-toggle", "automation-remove", "automation-cancel"
        ], registered );
        Assert.Equal( registered, AutomationStageCommands.Definitions.Select( command => command.Id ) );

        string[] stageEdits = [ AutomationStageCommands.Edit, AutomationStageCommands.MoveUp, AutomationStageCommands.MoveDown, AutomationStageCommands.Toggle, AutomationStageCommands.Remove ];
        Assert.All( stageEdits, id => Assert.Equal( AutomationText.AutomationPlanEmpty, router.Unavailable( id ) ) );
        Assert.Null( await router.ExecuteAsync( AutomationStageCommands.AddCss ) );
        Assert.Equal( AutomationText.AutomationNotRunning, await router.ExecuteAsync( AutomationStageCommands.Cancel ) );

        active!.Keep( new( [ .. Plan( "scent" ).Stages, .. Plan( "flavour" ).Stages ] ) );
        Assert.All( stageEdits, id => Assert.Equal( AutomationText.AutomationChooseStage, router.Unavailable( id ) ) );
        chosen = 0;
        Assert.Equal( AutomationText.AutomationStageCannotMove, router.Unavailable( AutomationStageCommands.MoveUp ) );
        Assert.Null( await router.ExecuteAsync( AutomationStageCommands.MoveDown ) );
        chosen = 1;
        Assert.Equal( AutomationText.AutomationStageCannotMove, router.Unavailable( AutomationStageCommands.MoveDown ) );
        Assert.Null( await router.ExecuteAsync( AutomationStageCommands.MoveUp ) );

        // A plan can be ordered without a book. Its rule editors read one.
        revision = "revision";
        Assert.Equal( "revision", router.Unavailable( AutomationStageCommands.Edit ) );
        Assert.Equal( "revision", router.Unavailable( AutomationStageCommands.AddText ) );
        Assert.Null( await router.ExecuteAsync( AutomationStageCommands.Remove ) );

        active = null;
        Assert.All( registered, id => Assert.Equal( "WorkspaceNotIncluded", router.Unavailable( id ) ) );
        Assert.Equal( [ AutomationStageCommands.AddCss, AutomationStageCommands.MoveDown, AutomationStageCommands.MoveUp, AutomationStageCommands.Remove ], executed );
        return;

        Task Run( string id )
        {
            executed.Add( id );
            return Task.CompletedTask;
        }
    }

    // #598 limits a plan to 64 stages (AutomationPlan.MaximumStages). #709 shows that limit before an editor opens.
    [ Fact( DisplayName = "A full plan refuses another stage and still allows edits" ) ]
    public void RefusesAStagePastTheLimit()
    {
        using SessionScope<EditingSession> view = new( Factory, new() );
        var ( _, router ) = OpenPlan( view, new( [ .. Enumerable.Repeat( Plan( "scent" ).Stages[ 0 ], AutomationPlan.MaximumStages ) ] ) );
        Assert.Equal( ErrorText.Format( PreparationText.AutomationPlanHasTooManyStages, AutomationPlan.MaximumStages ), router.Unavailable( AutomationStageCommands.AddMove ) );
        Assert.Null( router.Unavailable( AutomationStageCommands.Edit ) );
    }

    // #598 lets the user stop a dry run, and #648 lets an edit of the plan supersede an import still being read. #709 routes both
    // through the shared router, which holds back every other command while one runs.
    [ Fact( DisplayName = "Cancel stops a dry run and a stage edit supersedes an import that is still running" ) ]
    public async Task ReachesARunningCommand()
    {
        using SessionScope<EditingSession> view = new( Factory, await RevisionSessionAsync() );
        var active = view.Find<AutomationSession>()!;
        active.Keep( Plan( "flavour" ) );
        CommandRegistry<Declaration> router = new( () => null,
            () => [ .. AutomationCommands.Definitions.Concat( AutomationStageCommands.Definitions ).Select( command => new Declaration( command.Id ) ) ] );
        List<string> executed = [];
        var importing = new TaskCompletionSource();
        new AutomationCommands( () => active, () => null, () => true, key => key ).Register( router, DryRunAsync, Done, () => importing.Task, Done, Done );
        new AutomationStageCommands( () => active, () => 0, () => null, key => key ).Register( router, Run );

        await router.ExecuteAsync( AutomationCommands.DryRun );
        Assert.Equal( [ AutomationStageCommands.Cancel ], executed );
        Assert.False( active.Running );

        var import = router.ExecuteAsync( AutomationCommands.Import );
        await router.ExecuteAsync( AutomationStageCommands.Toggle );
        Assert.Equal( [ AutomationStageCommands.Cancel, AutomationStageCommands.Toggle ], executed );
        importing.SetResult();
        await import;
        return;

        async Task DryRunAsync() => Assert.Null( await active.PreviewAsync( () => _ = router.ExecuteAsync( AutomationStageCommands.Cancel ),
            _ =>
            {
            } ) );

        Task Run( string id )
        {
            executed.Add( id );
            if ( id == AutomationStageCommands.Cancel )
            {
                active.Cancel();
            }
            return Task.CompletedTask;
        }

        static Task Done() => Task.CompletedTask;
    }

    // #598 and #709. A running dry run reads the plan, so only Cancel is offered until it ends.
    [ Fact( DisplayName = "Only Cancel is offered while the plan runs" ) ]
    public async Task OffersCancelDuringARun()
    {
        using SessionScope<EditingSession> view = new( Factory, await RevisionSessionAsync() );
        var ( active, router ) = OpenPlan( view, Plan( "flavour" ) );
        var checkedRun = false;
        await active.PreviewAsync( Started, _ =>
        {
        } );
        Assert.True( checkedRun );
        // #760. A completed preview can still be dismissed, leaving the plan available for another run.
        Assert.NotNull( active.Preview );
        Assert.Null( router.Unavailable( AutomationStageCommands.Cancel ) );
        active.Cancel();
        Assert.Null( active.Preview );
        Assert.Single( active.Plan.Stages );
        Assert.Equal( AutomationText.AutomationNotRunning, router.Unavailable( AutomationStageCommands.Cancel ) );
        return;

        void Started()
        {
            Assert.Null( router.Unavailable( AutomationStageCommands.Cancel ) );
            foreach ( var command in AutomationStageCommands.Definitions.Where( command => command.Id != AutomationStageCommands.Cancel ) )
            {
                Assert.Equal( AutomationText.AutomationDryRunRunning, router.Unavailable( command.Id ) );
            }
            checkedRun = true;
        }
    }
}
