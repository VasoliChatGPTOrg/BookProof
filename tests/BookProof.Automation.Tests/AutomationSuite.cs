using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.Core;
using Vipl.BookProof.Modules;
using Vipl.BookProof.Preparation;
using Vipl.BookProof.TestFixtures;

namespace Vipl.BookProof.Automation.Tests;

internal sealed partial class AutomationSuite : BookFixtureSuite
{
    private static AutomationPlan Plan( string replacement )
    {
        var rules = ReviewRules( replacement );
        return new( [ AutomationStage.Of( "Rewrite", rules ) ] );
    }

    internal async Task<int> RunAsync()
    {
        // #585 and #682. Keeping one rule family must preserve a different family's latest edit in another window.
        await Test( "Independent rule libraries merge by rule family",
            () =>
        {
            var directory = Directory.CreateTempSubdirectory( "bookproof-rules" );
            try
            {
                var path = Path.Combine( directory.FullName, RuleLibraryStore.SettingsFileName );
                var first = new RuleLibraryStore( path );
                var second = new RuleLibraryStore( path );
                Check( first.Read() == new UserRuleLibrary() );
                Check( second.Keep( saved => saved with
                {
                    Css = "css"
                } ) );
                Check( first.Keep( saved => saved with
                {
                    Text = "text"
                } ) );
                Check( second.Read() == new UserRuleLibrary( "text", "css" ) );
            }
            finally
            {
                directory.Delete( true );
            }
            return Task.CompletedTask;
        } );

        var module = new AutomationModule();
        await using var provider = ModuleComposition.Build( new ServiceCollection(), [ module ] );
        var factory = provider.GetRequiredService<IServiceScopeFactory>();
        await CommandChecks( factory );
        await StageChecks( factory );
        await PreparationReviewChecks();
        await FileChecks( factory );

        // #648 and #598. An edition without this participant can still open and save the portable plan.
        await Test( "Omitting the participant leaves the stored plan and dirty state alone",
            () =>
        {
            var saved = AutomationPlanFile.Serialize( Plan( "flavour" ) );
            EditingSession session = new( workspace: new()
            {
                AutomationPlan = saved
            } );
            using var empty = ModuleComposition.Build( new ServiceCollection(), [ module ], disabled: new HashSet<ModuleId> { module.Descriptor.Id } );
            using SessionScope<EditingSession> document = new( empty.GetRequiredService<IServiceScopeFactory>(), session );
            Check( document.Find<AutomationSession>() is null );
            document.OnChanged();
            Check( session.Workspace.AutomationPlan == saved && !session.Dirty );
            return Task.CompletedTask;
        } );

        // #648 and #598. Save the plan before notifying other participants. Equal files must not create edits.
        await Test( "A second view adopts a plan change once without borrowing its dry run",
            () =>
        {
            EditingSession session = new();
            using SessionScope<EditingSession> first = new( factory, session );
            using SessionScope<EditingSession> next = new( factory, session );
            var writer = first.Find<AutomationSession>()!;
            var reader = next.Find<AutomationSession>()!;
            var plan = Plan( "scent" );
            var version = session.ChangeVersion;
            writer.Keep( plan );
            Check( session.Dirty && session.ChangeVersion == version + 1 && !session.CanUndo );
            next.OnChanged();
            Check( !ReferenceEquals( writer, reader ) && AutomationPlanFile.Serialize( reader.Plan ) == session.Workspace.AutomationPlan );
            session.MarkSaved();
            // TextTransformRule.Create assigns a new ID. Reopen the actual saved rules to keep their IDs.
            writer.Keep( reader.Plan );
            Check( !session.Dirty && session.ChangeVersion == version + 1 );
            writer.Keep( new( [] ) );
            next.OnChanged();
            Check( session.Workspace.AutomationPlan is null && reader.Plan.Stages.IsEmpty );
            return Task.CompletedTask;
        } );

        // #648. Two views of one session may overlap during language handover. The file picker can ignore cancellation.
        await Test( "Retiring the first view cancels only its pending plan read",
            async () =>
        {
            EditingSession session = new();
            using SessionScope<EditingSession> first = new( factory, session );
            using SessionScope<EditingSession> next = new( factory, session );
            TaskCompletionSource release = new( TaskCreationOptions.RunContinuationsAsynchronously );
            var accepted = new List<string>();
            var retired = Read( first, "retired" );
            var current = Read( next, "current" );
            first.Dispose();
            release.SetResult();
            await Task.WhenAll( retired, current );
            Check( accepted is [ "current" ] );
            return;

            Task Read( SessionScope<EditingSession> view, string name ) => view.Find<AutomationSession>()!.ImportAsync( async ticket =>
            {
                await release.Task;
                if ( ticket.IsCurrent )
                {
                    accepted.Add( name );
                }
                Check( ticket.Token.IsCancellationRequested == ( name == "retired" ) );
            } );
        } );

        // #648. A superseded request must neither publish nor cancel its successor on return.
        await Test( "A new file choice and a subsequent stage edit each retire the prior import",
            async () =>
        {
            EditingSession session = new();
            using SessionScope<EditingSession> document = new( factory, session );
            var automation = document.Find<AutomationSession>()!;
            await automation.ImportAsync( async older =>
            {
                await automation.ImportAsync( newer =>
                {
                    Check( older is { IsCurrent: false, Token.IsCancellationRequested: true } && newer.IsCurrent );
                    automation.Keep( Plan( "scent" ) );
                    Check( newer is { IsCurrent: false, Token.IsCancellationRequested: true } );
                    return Task.CompletedTask;
                } );
                Check( !older.IsCurrent );
            } );
        } );

        // #648 and #469. A dry run uses the current revision, never applies it and never outlives the view.
        await Test( "Cancel and replacement discard the dry run without touching the revision or history",
            async () =>
        {
            var book = await Book.LoadAsync( Path.Combine( AppContext.BaseDirectory, "Samples", "revision.epub" ) );
            var source = book.GetDocumentSource( "book.xhtml" );
            EditingSession session = new();
            session.SetBook( BookSide.Revision, book );
            using SessionScope<EditingSession> document = new( factory, session );
            var automation = document.Find<AutomationSession>()!;
            automation.Keep( Plan( "scent" ) );
            session.MarkSaved();
            var canceled = await automation.PreviewAsync( automation.Cancel, _ =>
            {
            } );
            Check( canceled is null && automation is { Running: false, Preview: null } );
            var preview = await automation.PreviewAsync( () => Check( automation.Running ), _ =>
            {
            } );
            Check( preview is { Refusal: null, Files.Length: 1 } && ReferenceEquals( automation.Preview, preview ) );
            Check( session is { Dirty: false, CanUndo: false } && book.GetDocumentSource( "book.xhtml" ) == source );
            automation.Keep( Plan( "flavour" ) );
            Check( automation.Preview is null );
            var fresh = await automation.PreviewAsync( () =>
            {
            }, _ =>
            {
            } );
            automation.Applied( preview! );
            Check( fresh is not null && ReferenceEquals( automation.Preview, fresh ) );
            document.Dispose();
            Check( automation.Preview is null && !session.CanUndo );
        } );

        return Complete();
    }
}
