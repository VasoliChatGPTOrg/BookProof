using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.Core;
using Vipl.BookProof.Modules;

namespace Vipl.BookProof.Automation.Tests;

internal sealed partial class AutomationSuite
{
    private async Task StageChecks( IServiceScopeFactory factory )
    {
        // #648 and #598 (3a186129). An editor may finish before the other view's notification arrives.
        await WithEditor( "Neither a new stage nor replacement rules overwrite another view's saved plan",
            async ( session, first, editor ) =>
        {
            using SessionScope<EditingSession> second = new( factory, session );
            var peer = second.Find<AutomationSession>()!;
            editor.Keep( Plan( "aroma" ) );
            second.OnChanged();
            var late = Plan( "late" ).Stages[ 0 ];
            TaskCompletionSource<AutomationStage?> answer = new( TaskCreationOptions.RunContinuationsAsynchronously );
            var adding = editor.EditStageAsync( null, _ => answer.Task );
            var replacing = editor.EditStageAsync( 0, _ => answer.Task );
            peer.Keep( Plan( "scent" ) );
            session.MarkSaved();
            var version = session.ChangeVersion;
            answer.SetResult( late );
            Check( await adding is null && await replacing is null );
            first.OnChanged();
            Check( AutomationPlanFile.Serialize( editor.Plan ) == AutomationPlanFile.Serialize( peer.Plan ) );
            Check( !session.Dirty && session.ChangeVersion == version && !session.CanUndo );
        } );

        // #648. A language handover can retire a participant while the same book stays open.
        await WithEditor( "Retiring the editor or replacing its revision discards a late answer",
            async ( session, first, editor ) =>
        {
            TaskCompletionSource<AutomationStage?> answer = new( TaskCreationOptions.RunContinuationsAsynchronously );
            var retired = editor.EditStageAsync( null, _ => answer.Task );
            first.Dispose();
            answer.SetResult( Plan( "aroma" ).Stages[ 0 ] );
            Check( await retired is null && session.Workspace.AutomationPlan is null );

            using SessionScope<EditingSession> second = new( factory, session );
            TaskCompletionSource<AutomationStage?> replacement = new( TaskCreationOptions.RunContinuationsAsynchronously );
            var replaced = second.Find<AutomationSession>()!.EditStageAsync( null, _ => replacement.Task );
            var other = await RevisionSessionAsync();
            session.SetBook( BookSide.Revision, other.Project.After! );
            var version = session.ChangeVersion;
            replacement.SetResult( Plan( "scent" ).Stages[ 0 ] );
            Check( await replaced is null );
            Check( session.Workspace.AutomationPlan is null && session.ChangeVersion == version );
        } );

        // #598 and #648. Rule editors change only rules. Preserve the enable flag, document scope and stage selection.
        await WithEditor( "Rule edits keep scope and enablement and stage actions follow the selected row",
            async ( session, _, editor ) =>
        {
            var initial = Plan( "aroma" ).Stages[ 0 ];
            var next = Plan( "scent" ).Stages[ 0 ];
            Check( await editor.EditStageAsync( null, _ => Task.FromResult<AutomationStage?>( initial ) ) is { Selected: 0 } );
            Check( editor.ToggleStage( 0 ) is { Stage.Enabled: false } );
            Check( editor.ScopeStage( 0, [ "b.xhtml", "a.xhtml" ] ) is { Stage.Scope: [ "a.xhtml", "b.xhtml" ] } );
            var version = session.ChangeVersion;
            Check( editor.ScopeStage( 0, [ "a.xhtml", "b.xhtml" ] ) is null );
            Check( await editor.EditStageAsync( 0, _ => Task.FromResult<AutomationStage?>( null ) ) is null );
            Check( session.ChangeVersion == version );
            var edit = await editor.EditStageAsync( 0, _ => Task.FromResult<AutomationStage?>( next ) );
            Check( edit is { Selected: 0, Stage.Enabled: false, Stage.Scope: [ "a.xhtml", "b.xhtml" ] } );
            Check( ReferenceEquals( edit!.Stage.TextRules, next.TextRules ) );
            Check( await editor.EditStageAsync( null, _ => Task.FromResult<AutomationStage?>( initial ) ) is { Selected: 1 } );
            Check( editor.MoveStage( 0, - 1 ) is null && editor.MoveStage( 1, 1 ) is null );
            Check( editor.MoveStage( 0, 1 ) is { Selected: 1, Stage.Enabled: false } );
            Check( editor.RemoveStage( 1 ) is { Selected: 0, Stage.Enabled: false } );
            Check( editor.RemoveStage( 0 ) is { Selected: - 1 } );
            Check( editor.Plan.Stages.IsEmpty && session.Workspace.AutomationPlan is null && !session.CanUndo );
        } );

        // #469, #598. A full plan may still edit or remove a row. An obsolete selection must never open a dialog.
        await WithEditor( "The stage limit applies to additions only and an invalid selection is harmless",
            async ( _, _, editor ) =>
        {
            var initial = Plan( "scent" ).Stages[ 0 ];
            editor.Keep( new( [ .. Enumerable.Repeat( initial, AutomationPlan.MaximumStages ) ] ) );
            Check( !editor.CanAddStage && await editor.EditStageAsync( null, Unexpected ) is null );
            Check( await editor.EditStageAsync( - 1, Unexpected ) is null && await editor.EditStageAsync( AutomationPlan.MaximumStages, Unexpected ) is null );
            const int last = AutomationPlan.MaximumStages - 1;
            Check( await editor.EditStageAsync( last, _ => Task.FromResult<AutomationStage?>( Plan( "flavour" ).Stages[ 0 ] ) ) is not null );
            Check( editor.RemoveStage( last ) is not null && editor.CanAddStage );
            Check( editor.ToggleStage( last ) is null && editor.ScopeStage( last, [] ) is null && editor.RemoveStage( last ) is null );
            return;

            static Task<AutomationStage?> Unexpected( AutomationStage? _ ) => throw new InvalidOperationException( "Unexpected editor" );
        } );
        return;

        Task WithEditor( string name, Func<EditingSession, SessionScope<EditingSession>, AutomationSession, Task> run ) => Test( name,
            async () =>
        {
            var session = await RevisionSessionAsync();
            using SessionScope<EditingSession> view = new( factory, session );
            await run( session, view, view.Find<AutomationSession>()! );
        } );
    }

    private static async Task<EditingSession> RevisionSessionAsync()
    {
        EditingSession session = new();
        session.SetBook( BookSide.Revision, await Book.LoadAsync( Path.Combine( AppContext.BaseDirectory, "Samples", "revision.epub" ) ) );
        return session;
    }
}
