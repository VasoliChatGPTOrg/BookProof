using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.Core;
using Vipl.BookProof.Modules;
using Vipl.BookProof.TestFixtures;

namespace Vipl.BookProof.SourceEditing.Tests;

internal sealed class SourceEditingSuite : BookFixtureSuite
{
    private const string Path = "first.xhtml";

    internal async Task<int> RunAsync()
    {
        await using var host = ModuleComposition.Build( new ServiceCollection(), [ new SourceEditingModule() ] );
        var factory = host.GetRequiredService<IServiceScopeFactory>();

        // #646 and #632. Keep exact IDs and await the active editor's navigation, including local references (5d28a33c).
        await WithEditor( "Source routing keeps navigation pending and rejects unknown suffixes",
            async ( view, _ ) =>
        {
            var router = view.Router;
            Check( SourceCommands.Definitions.Length == 9 );
            foreach ( var item in SourceCommands.Definitions )
            {
                Check( router.HasHandler( item.Id ) && !router.HasHandler( item.Id + "-absent" ) );
            }
            TaskCompletionSource ready = new();
            view.Navigation = ready.Task;
            var pending = router.ExecuteAsync( "source-open-reference" );
            Check( !pending.IsCompleted && view.Actions is [ SourceAction.OpenReference ] );
            ready.SetResult();
            Check( await pending is null );
            await view.Execute( "source-match-tag", "source-match-bracket", "source-go-line" );
            Check( view.Actions is [ SourceAction.OpenReference, SourceAction.MatchTag, SourceAction.MatchBracket, SourceAction.GoToLine ] );
        } );

        // #646 and #648. A read-only Original allows Find but never Replace. Focus and disposal belong to one view.
        await Test( "Checking source availability never opens a draft or borrows another window's editor",
            async () =>
        {
            var session = await CodeSession();
            using var first = new SessionScope<EditingSession>( factory, session );
            using var second = new SessionScope<EditingSession>( factory, session );
            var owner = new Editor( first );
            var other = new Editor( second )
            {
                Visible = false
            };
            Check( owner.Router.Unavailable( "source-replace" ) is null );
            Check( other.Router.Unavailable( "source-find" ) == "sr UseCodeOrSplitInATextualBookResource" );
            Check( session.Buffers.Count == 0 );
            Check( await owner.Router.ExecuteAsync( "source-replace" ) is null );
            first.Dispose();
            Check( await owner.Router.ExecuteAsync( "source-find" ) == "sr WorkspaceNotIncluded" );
            Check( owner.Searches is [ true ] );
            other.Visible = true;
            session.SetBook( BookSide.Original, await ChapterBook( ( Path, "<p>Before</p>" ) ) );
            session.Workspace.Editor = EditorView.Design;
            Check( other.Router.Unavailable( "source-go-line" ) is not null );
            session.Workspace.Editor = EditorView.Split;
            Check( await other.Router.ExecuteAsync( "source-replace" ) == "sr ThisSourceIsReadOnlyUseFindToInspect" );
            Check( await other.Router.ExecuteAsync( "source-find" ) is null && other.Searches is [ false ] );
            Check( session.Buffers.Count == 0 );
        } );

        // #646 and #648. A removed resource must stop accepting navigation before the next session notification.
        await WithEditor( "A resource change invalidates the previous source description at the same path",
            async ( view, session ) =>
        {
            var resources = session.Project.After!.Resources;
            var bytes = resources[ Path ];
            const string match = "source-match-tag";
            Check( view.Router.Unavailable( match ) is null );
            Check( resources.Remove( Path ) );
            Check( await view.Router.ExecuteAsync( match ) is not null && view.Actions.Count == 0 );
            resources.Add( Path, bytes );
            Check( view.Router.Unavailable( match ) is null );
            session.SetBook( BookSide.Revision, await ChapterBook( ( "replacement.xhtml", "<p>New</p>" ) ) );
            session.Workspace.ActivePath = Path;
            session.Workspace.Editor = EditorView.Code;
            Check( view.Router.Unavailable( match ) is not null );
        } );

        // #646. Fold commands use live analysis and retain the refusal order from e66726d5, independently of navigation.
        await WithEditor( "Only a current fold analysis with regions can change the source view",
            async ( view, _ ) =>
        {
            var router = view.Router;
            const string toggle = "source-toggle-fold";
            Check( router.Unavailable( toggle ) == "sr EnableFoldingInCodeAndSplitPreferencesForThis" );
            view.Folds = new( false, false, "analysis failed" );
            Check( await router.ExecuteAsync( toggle ) == "analysis failed" && router.Unavailable( "source-go-line" ) is null );
            view.Folds = new( false, false, null );
            Check( router.Unavailable( toggle ) == "sr SourceFoldingIsRefreshingRetryShortly" );
            view.Folds = new( true, false, null );
            Check( router.Unavailable( toggle ) == "sr ThisSourceHasNoCompleteMultilineFoldableRegions" );
            view.Folds = new( true, true, null );
            await view.Execute( toggle, "source-collapse-folds", "source-expand-folds" );
            Check( view.Actions is [ SourceAction.ToggleFold, SourceAction.CollapseFolds, SourceAction.ExpandFolds ] );
        } );
        return Complete();

        Task WithEditor( string name, Func<Editor, EditingSession, Task> verify ) => Test( name,
            async () =>
        {
            var session = await CodeSession();
            using var scope = new SessionScope<EditingSession>( factory, session );
            await verify( new( scope ), session );
        } );
    }

    private static async Task<EditingSession> CodeSession()
    {
        var session = new EditingSession();
        session.SetBook( BookSide.Revision, await ChapterBook( ( Path, "<p>After</p>" ) ) );
        session.Workspace.Editor = EditorView.Code;
        return session;
    }

    private sealed class Editor
    {
        internal bool Visible { get; set; } = true;
        internal SourceFolds? Folds { get; set; }
        internal Task Navigation { get; set; } = Task.CompletedTask;
        internal List<SourceAction> Actions { get; } = [];
        internal List<bool> Searches { get; } = [];
        internal CommandRegistry<ICommandDeclaration> Router { get; } = new( () => null, () => [] );

        internal Editor( SessionScope<EditingSession> scope )
        {
            var view = scope.Find<SourceEditingSession>();
            SourceCommands commands = new( () => view, ( _, path ) => Visible && path == Path, () => Folds, key => "sr " + key );
            commands.Register( Router, Actions.Add, Navigate, Search );
        }

        internal async Task Execute( params string[] ids )
        {
            foreach ( var id in ids )
            {
                Check( await Router.ExecuteAsync( id ) is null, id );
            }
        }

        private Task Navigate( SourceAction action )
        {
            Actions.Add( action );
            return Navigation;
        }

        private Task Search( bool replace )
        {
            Searches.Add( replace );
            return Task.CompletedTask;
        }
    }
}
