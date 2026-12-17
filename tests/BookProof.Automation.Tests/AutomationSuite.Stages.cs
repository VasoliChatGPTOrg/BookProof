using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.Core;
using Vipl.BookProof.Modules;
using Vipl.BookProof.Preparation;
using Xunit;

namespace Vipl.BookProof.Automation.Tests;

public sealed partial class AutomationSuite
{
    // #598 (per-change staged selection), owner decision of 2026-12-10: the view rejects one change of its dry run and the
    // reconsidered run becomes the shown one, so Apply writes the remaining changes only; accepting the change again restores it.
    [ Fact( DisplayName = "Rejecting one change of the shown dry run reconsiders the plan and Apply writes only the accepted changes" ) ]
    public async Task ReevaluatesRejectedChanges()
    {
        await using var provider = ModuleComposition.Build( new ServiceCollection(), [ new AutomationModule() ] );
        var factory = provider.GetRequiredService<IServiceScopeFactory>();
        await WithEditor( factory,
            async ( session, _, editor ) =>
        {
            TransformRuleSet spelling = new( [ TextTransformRule.Create( "Spelling", TextMatchKind.Literal, "judgement", "judgment" ) ] );
            editor.Keep( new( [ AutomationStage.Of( "Spelling", spelling ) ] ) );
            var preview = await PreviewPlan( editor );
            Assert.True( preview is { Refusal: null, Changes.Length: 2 }, "The dry run did not list both spellings" );
            var rejected = preview!.Changes[ 0 ];
            var reconsidered = await editor.ChooseChangeAsync( rejected, accepted: false );
            Assert.True( reconsidered is not null && ReferenceEquals( editor.Preview, reconsidered ) && !reconsidered.Writes( rejected ) && reconsidered.Rejected.SetEquals( [ rejected ] ) && reconsidered.Changes.Skip( 1 ).All( reconsidered.Writes ) );
            var restored = await editor.ChooseChangeAsync( rejected, accepted: true );
            Assert.True( restored is { Rejected.IsEmpty: true } && restored.Writes( rejected ) );
            await editor.ChooseChangeAsync( rejected, accepted: false );
            var applied = await editor.ApplyAsync( [ 0 ], ct: TestContext.Current.CancellationToken );
            var written = session.Project.After!.GetDocumentSource( "book.xhtml" );
            Assert.True( applied is { Files: 1 } && session.HistoryCount == 1 && written.Contains( "The judgement of taste", StringComparison.Ordinal ) && written.Contains( "a judgment of knowledge", StringComparison.Ordinal ), "Apply did not keep the rejected change as written and write the others" );
        } );
    }

    // #648 and #598 (3a186129). Selected rows can arrive out of order. Only stages that ran can be applied.
    [ Fact( DisplayName = "A partial Apply preserves execution order, ignores disabled rows and creates one undo step" ) ]
    public async Task AppliesEnabledRows()
    {
        await using var provider = ModuleComposition.Build( new ServiceCollection(), [ new AutomationModule() ] );
        var factory = provider.GetRequiredService<IServiceScopeFactory>();
        await WithEditor( factory,
            async ( session, _, editor ) =>
        {
            var original = session.Project.After!.GetDocumentSource( "book.xhtml" );
            var first = Plan( "scent" ).Stages[ 0 ];
            var disabled = Plan( "ignored" ).Stages[ 0 ] with
            {
                Enabled = false
            };
            var last = Plan( "flavour" ).Stages[ 0 ];
            editor.Keep( new( [ first, disabled, last ] ) );
            var preview = await PreviewPlan( editor );
            Assert.True( preview is { Refusal: null, Stages.Length: 3 } );
            Assert.True( editor.ChosenStages( [ 2, 1, - 1, 0, 2, 3 ] ).SequenceEqual( [ 1, 3 ] ) );
            Assert.True( await editor.ApplyAsync( [ 1, 3 ], ct: TestContext.Current.CancellationToken ) is null && ReferenceEquals( editor.Preview, preview ) );
            var applied = await editor.ApplyAsync( [ 2, 2, 1 ], ct: TestContext.Current.CancellationToken );
            Assert.True( applied is { Stages: 1, Files: 1 } && editor.Preview is null );
            Assert.True( session.HistoryCount == 1 && session.Project.After!.GetDocumentSource( "book.xhtml" ).Contains( "flavour", StringComparison.Ordinal ) );
            Assert.True( await editor.ApplyAsync( [ 0 ], ct: TestContext.Current.CancellationToken ) is null );
            await session.UndoAsync( ct: TestContext.Current.CancellationToken );
            Assert.True( session.Project.After!.GetDocumentSource( "book.xhtml" ) == original && !session.CanUndo );
        } );
    }

    // #648 (02112ee9). The project can already contain another plan before the queued change reaches this view.
    [ Fact( DisplayName = "Apply cannot use an old plan or a matching document in a replacement book" ) ]
    public async Task RejectsStalePlans()
    {
        await using var provider = ModuleComposition.Build( new ServiceCollection(), [ new AutomationModule() ] );
        var factory = provider.GetRequiredService<IServiceScopeFactory>();
        await WithEditor( factory,
            async ( session, view, editor ) =>
        {
            editor.Keep( Plan( "scent" ) );
            Assert.True( await PreviewPlan( editor ) is { Files.Length: 1 } );
            using SessionScope<EditingSession> peer = new( factory, session );
            peer.Find<AutomationSession>()!.Keep( Plan( "flavour" ) );
            session.MarkSaved();
            Assert.True( await editor.ApplyAsync( [ 0 ], ct: TestContext.Current.CancellationToken ) is null );
            Assert.True( session is { Dirty: false, CanUndo: false } );
            view.OnChanged();
            Assert.True( await PreviewPlan( editor ) is { Files.Length: 1 } );
            var replacement = await RevisionSessionAsync();
            session.SetBook( BookSide.Revision, replacement.Project.After! );
            var version = session.ChangeVersion;
            Assert.True( await editor.ApplyAsync( [ 0 ], ct: TestContext.Current.CancellationToken ) is null && session.ChangeVersion == version && !session.CanUndo );
            Assert.True( editor.Preview is null && ReferenceEquals( session.Project.After, replacement.Project.After ) );
        } );
    }

    // #648 and #598 (3a186129). An editor may finish before the other view's notification arrives.
    [ Fact( DisplayName = "Neither a new stage nor replacement rules overwrite another view's saved plan" ) ]
    public async Task ProtectsConcurrentEdits()
    {
        await using var provider = ModuleComposition.Build( new ServiceCollection(), [ new AutomationModule() ] );
        var factory = provider.GetRequiredService<IServiceScopeFactory>();
        await WithEditor( factory,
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
            Assert.True( await adding is null && await replacing is null );
            first.OnChanged();
            Assert.True( AutomationPlanFile.Serialize( editor.Plan ) == AutomationPlanFile.Serialize( peer.Plan ) );
            Assert.True( !session.Dirty && session.ChangeVersion == version && !session.CanUndo );
        } );
    }

    // #648. A language handover can retire a participant while the same book stays open.
    [ Fact( DisplayName = "Retiring the editor or replacing its revision discards a late answer" ) ]
    public async Task DiscardsLateAnswers()
    {
        await using var provider = ModuleComposition.Build( new ServiceCollection(), [ new AutomationModule() ] );
        var factory = provider.GetRequiredService<IServiceScopeFactory>();
        await WithEditor( factory,
            async ( session, first, editor ) =>
        {
            TaskCompletionSource<AutomationStage?> answer = new( TaskCreationOptions.RunContinuationsAsynchronously );
            var retired = editor.EditStageAsync( null, _ => answer.Task );
            first.Dispose();
            answer.SetResult( Plan( "aroma" ).Stages[ 0 ] );
            Assert.True( await retired is null && session.Workspace.AutomationPlan is null );
            using SessionScope<EditingSession> second = new( factory, session );
            TaskCompletionSource<AutomationStage?> replacement = new( TaskCreationOptions.RunContinuationsAsynchronously );
            var replaced = second.Find<AutomationSession>()!.EditStageAsync( null, _ => replacement.Task );
            var other = await RevisionSessionAsync();
            session.SetBook( BookSide.Revision, other.Project.After! );
            var version = session.ChangeVersion;
            replacement.SetResult( Plan( "scent" ).Stages[ 0 ] );
            Assert.True( await replaced is null );
            Assert.True( session.Workspace.AutomationPlan is null && session.ChangeVersion == version );
        } );
    }

    // #598 and #648. Rule editors change only rules. Preserve the enable flag, document scope and stage selection.
    [ Fact( DisplayName = "Rule edits keep scope and enablement and stage actions follow the selected row" ) ]
    public async Task PreservesRuleScope()
    {
        await using var provider = ModuleComposition.Build( new ServiceCollection(), [ new AutomationModule() ] );
        var factory = provider.GetRequiredService<IServiceScopeFactory>();
        await WithEditor( factory,
            async ( session, _, editor ) =>
        {
            var initial = Plan( "aroma" ).Stages[ 0 ];
            var next = Plan( "scent" ).Stages[ 0 ];
            Assert.True( await editor.EditStageAsync( null, _ => Task.FromResult<AutomationStage?>( initial ) ) is { Selected: 0 } );
            Assert.True( editor.ToggleStage( 0 ) is { Stage.Enabled: false } );
            Assert.True( editor.ScopeStage( 0, [ "b.xhtml", "a.xhtml" ] ) is { Stage.Scope: [ "a.xhtml", "b.xhtml" ] } );
            var version = session.ChangeVersion;
            Assert.True( editor.ScopeStage( 0, [ "a.xhtml", "b.xhtml" ] ) is null );
            Assert.True( await editor.EditStageAsync( 0, _ => Task.FromResult<AutomationStage?>( null ) ) is null );
            Assert.True( session.ChangeVersion == version );
            var edit = await editor.EditStageAsync( 0, _ => Task.FromResult<AutomationStage?>( next ) );
            Assert.True( edit is { Selected: 0, Stage.Enabled: false, Stage.Scope: [ "a.xhtml", "b.xhtml" ] } );
            Assert.True( ReferenceEquals( edit!.Stage.TextRules, next.TextRules ) );
            Assert.True( await editor.EditStageAsync( null, _ => Task.FromResult<AutomationStage?>( initial ) ) is { Selected: 1 } );
            Assert.True( editor.MoveStage( 0, - 1 ) is null && editor.MoveStage( 1, 1 ) is null );
            Assert.True( editor.MoveStage( 0, 1 ) is { Selected: 1, Stage.Enabled: false } );
            Assert.True( editor.RemoveStage( 1 ) is { Selected: 0, Stage.Enabled: false } );
            Assert.True( editor.RemoveStage( 0 ) is { Selected: - 1 } );
            Assert.True( editor.Plan.Stages.IsEmpty && session.Workspace.AutomationPlan is null && !session.CanUndo );
        } );
    }

    // #469, #598. A full plan may still edit or remove a row. An obsolete selection must never open a dialog.
    [ Fact( DisplayName = "The stage limit applies to additions only and an invalid selection is harmless" ) ]
    public async Task EnforcesStageLimit()
    {
        await using var provider = ModuleComposition.Build( new ServiceCollection(), [ new AutomationModule() ] );
        var factory = provider.GetRequiredService<IServiceScopeFactory>();
        await WithEditor( factory,
            async ( _, _, editor ) =>
        {
            var initial = Plan( "scent" ).Stages[ 0 ];
            editor.Keep( new( [ .. Enumerable.Repeat( initial, AutomationPlan.MaximumStages ) ] ) );
            Assert.True( !editor.CanAddStage && await editor.EditStageAsync( null, Unexpected ) is null );
            Assert.True( await editor.EditStageAsync( - 1, Unexpected ) is null && await editor.EditStageAsync( AutomationPlan.MaximumStages, Unexpected ) is null );
            const int last = AutomationPlan.MaximumStages - 1;
            Assert.True( await editor.EditStageAsync( last, _ => Task.FromResult<AutomationStage?>( Plan( "flavour" ).Stages[ 0 ] ) ) is not null );
            Assert.True( editor.RemoveStage( last ) is not null && editor.CanAddStage );
            Assert.True( editor.ToggleStage( last ) is null && editor.ScopeStage( last, [] ) is null && editor.RemoveStage( last ) is null );
            return;
            static Task<AutomationStage?> Unexpected( AutomationStage? _ ) => throw new InvalidOperationException( "Unexpected editor" );
        } );
    }

    private static async Task WithEditor( IServiceScopeFactory factory, Func<EditingSession, SessionScope<EditingSession>, AutomationSession, Task> run )
    {
        var session = await RevisionSessionAsync();
        using SessionScope<EditingSession> view = new( factory, session );
        await run( session, view, view.Find<AutomationSession>()! );
    }

    private static Task<AutomationPreview?> PreviewPlan( AutomationSession editor ) => editor.PreviewAsync( () => Assert.True( editor.Running ), _ =>
    {
    } );

    private static async Task<EditingSession> RevisionSessionAsync()
    {
        EditingSession session = new();
        session.SetBook( BookSide.Revision, await Book.LoadAsync( Path.Combine( AppContext.BaseDirectory, "Samples", "revision.epub" ), ct: TestContext.Current.CancellationToken ) );
        return session;
    }
}
