using System.Collections.Immutable;
using System.Text;
using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.Core;
using Vipl.BookProof.Modules;
using Vipl.BookProof.Preparation;
using Vipl.BookProof.Preparation.Localization;
using Xunit;

namespace Vipl.BookProof.Automation.Tests;

public sealed partial class AutomationSuite
{
    private static Task<string?> PickPlan() => Task.FromResult<string?>( Path.Combine( "plans", "chosen.bpautomation" ) );
    // #648 and #598 (2d15ab14, 94827677). Another window saves first. Its notification arrives after the reader.
    [ Fact( DisplayName = "An import cannot replace a plan already saved by a second view" ) ]
    public async Task ProtectsCompetingSave()
    {
        await using var provider = ModuleComposition.Build( new ServiceCollection(), [ new AutomationModule() ] );
        var factory = provider.GetRequiredService<IServiceScopeFactory>();
        await WithoutRevision( factory,
            async ( session, first, reader ) =>
        {
            using SessionScope<EditingSession> next = new( factory, session );
            TaskCompletionSource<ImmutableArray<byte>> read = new( TaskCreationOptions.RunContinuationsAsynchronously );
            var pending = reader.ImportPlanAsync( PickPlan, ( _, _ ) => read.Task );
            Assert.True( !pending.IsCompleted );
            next.Find<AutomationSession>()!.Keep( Plan( "newer" ) );
            session.MarkSaved();
            var saved = session.Workspace.AutomationPlan;
            var version = session.ChangeVersion;
            read.SetResult( [ .. Encoding.UTF8.GetBytes( AutomationPlanFile.Serialize( Plan( "earlier" ) ) ) ] );
            Assert.True( await pending is null, "The late import reported a change over the newer plan" );
            Assert.True( session.Workspace.AutomationPlan == saved && session.ChangeVersion == version && !session.Dirty );
            first.OnChanged();
            Assert.True( AutomationPlanFile.Serialize( reader.Plan ) == saved );
        } );
    }

    // #648 and #469 (3a186129). Decode the whole file before replacing any existing rules.
    [ Fact( DisplayName = "A UTF-8 signature is allowed and an invalid byte inside a rule refuses the entire import" ) ]
    public async Task RejectsInvalidBytes()
    {
        await using var provider = ModuleComposition.Build( new ServiceCollection(), [ new AutomationModule() ] );
        var factory = provider.GetRequiredService<IServiceScopeFactory>();
        await WithoutRevision( factory,
            async ( session, _, editor ) =>
        {
            var text = AutomationPlanFile.Serialize( Plan( "colour" ) );
            ImmutableArray<byte> bytes = [ .. Encoding.UTF8.Preamble, .. Encoding.UTF8.GetBytes( text ) ];
            var accepted = await editor.ImportPlanAsync( PickPlan, ( _, _ ) => Task.FromResult( bytes ) );
            Assert.True( accepted is { FileName: "chosen.bpautomation", Refusal: null } && ReferenceEquals( accepted.Plan, editor.Plan ) );
            Assert.True( session.Workspace.AutomationPlan == text );
            session.MarkSaved();
            var version = session.ChangeVersion;
            var index = bytes.AsSpan().IndexOf( "colour"u8 );
            Assert.True( index >= 0 );
            var refused = await editor.ImportPlanAsync( PickPlan, ( _, _ ) => Task.FromResult( bytes.SetItem( index, 0xff ) ) );
            Assert.True( refused?.Refusal == PreparationText.TheAutomationPlanFileCannotBeRead );
            Assert.True( session.Workspace.AutomationPlan == text && session.ChangeVersion == version && !session.Dirty );
        } );
    }

    // #648 and #598 (2d15ab14). Retire success and refusal together, even if the writer ignores view changes.
    [ Fact( DisplayName = "Only the current export can write after a picker or report its final outcome" ) ]
    public async Task RestrictsExports()
    {
        await using var provider = ModuleComposition.Build( new ServiceCollection(), [ new AutomationModule() ] );
        var factory = provider.GetRequiredService<IServiceScopeFactory>();
        await WithoutRevision( factory,
            async ( _, scope, editor ) =>
        {
            editor.Keep( Plan( "aroma" ) );
            TaskCompletionSource<string?> picker = new( TaskCreationOptions.RunContinuationsAsynchronously );
            var pending = editor.ExportPlanAsync( () => picker.Task, ( _, _ ) => throw new InvalidOperationException( "The retired file picker started a write" ) );
            var current = await editor.ExportPlanAsync( PickPlan, ( _, _ ) => Task.CompletedTask );
            Assert.True( current is { FileName: "chosen.bpautomation", Refusal: null } && ReferenceEquals( current.Plan, editor.Plan ) );
            picker.SetResult( "earlier.bpautomation" );
            Assert.True( await pending is null );
            var failure = new IOException( "writer failure" );
            var refused = await editor.ExportPlanAsync( PickPlan, ( _, _ ) => Task.FromException( failure ) );
            Assert.True( refused?.Refusal == failure.Message );
            var retired = await editor.ExportPlanAsync( PickPlan,
                ( plan, path ) =>
            {
                Assert.True( ReferenceEquals( editor.Plan, plan ) && Path.GetFileName( path ) == current?.FileName );
                editor.Keep( Plan( "newer" ) );
                return Task.FromException( failure );
            } );
            Assert.True( retired is null );
            var closed = await editor.ExportPlanAsync( PickPlan, ( _, _ ) =>
            {
                scope.Dispose();
                return Task.CompletedTask;
            } );
            Assert.True( closed is null );
        } );
    }

    // #598. Portable plans must remain usable before the first book opens.
    private static async Task WithoutRevision( IServiceScopeFactory factory, Func<EditingSession, SessionScope<EditingSession>, AutomationSession, Task> run )
    {
        EditingSession session = new();
        using SessionScope<EditingSession> scope = new( factory, session );
        await run( session, scope, scope.Find<AutomationSession>()! );
        Assert.True( session.Project.After is null && !session.CanUndo );
    }
}
