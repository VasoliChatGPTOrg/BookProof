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
            // #646 and #648. The former window cannot open a preview or mutate the scope after disposal.
            Check( await owner.Router.ExecuteAsync( "clean-html" ) == "sr WorkspaceNotIncluded" );
            Check( await owner.Router.ExecuteAsync( "scope-current-xhtml" ) == "sr WorkspaceNotIncluded" );
            Check( owner.Transforms.Count == 0 );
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

        // #646 and #277 (46064a95). Scope follows the live content selection, while formatting can start without a buffer.
        await WithEditor( "Source transforms share the exact palette order and block stale scope choices",
            async ( view, session ) =>
        {
            var ids = SourceTransformCommands.Formatting.Concat( SourceTransformCommands.Tags )
                .Concat( SourceTransformCommands.Options )
                .Select( command => command.Id )
                .ToArray();
            Check( ids.SequenceEqual( [ "format-source", "source-scope", "clean-html", "source-wrap", "source-unwrap", "source-rename", "source-format-options" ] ) );
            foreach ( var id in ids )
            {
                Check( view.Router.HasHandler( id ) && !view.Router.HasHandler( id + "-absent" ) );
                Check( view.Router.Unavailable( id ) is null );
            }
            Check( session.Buffers.Count == 0 );
            TaskCompletionSource confirm = new();
            view.Cleanup = confirm.Task;
            var pending = view.Router.ExecuteAsync( "clean-html" );
            Check( !pending.IsCompleted );
            confirm.SetResult();
            Check( await pending is null );
            await view.Execute( "format-source", "source-format-options", "source-scope", "scope-source-selection", "scope-source-book", "scope-current-xhtml" );
            Check( view.Transforms is [ "clean", "format", "configure", "choose", "scope-source-selection", "scope-source-book", "scope-current-xhtml" ] );
            view.SelectionError = "no selection";
            Check( await view.Router.ExecuteAsync( "scope-source-book" ) == view.SelectionError );
            Check( view.Router.Unavailable( "source-scope" ) == view.SelectionError );
            Check( view.Transforms.Count == 7 && session.Buffers.Count == 0 );
        } );

        // #646 and 464488f1. Each structural operation maps both ends of a reverse selection, even after the tag changes length.
        await WithEditor( "Source tag edits keep the reverse range and leave the buffer transaction to the editor",
            async ( view, session ) =>
        {
            var draft = session.Open( BookSide.Revision, Path ).Draft;
            var start = draft.IndexOf( "After", StringComparison.Ordinal );
            await view.Execute( "source-wrap", "source-rename", "source-unwrap" );
            Check( view.Tags is [ { Prompt: SourceTagPrompt.Wrap }, { Prompt: SourceTagPrompt.Rename }, { Prompt: SourceTagPrompt.None } ] );
            var wrapped = view.Tags[ 0 ].Apply( draft, start + "After".Length, start, "em" );
            Check( wrapped.Text.Contains( "<em>After</em>" ) && wrapped.Anchor > wrapped.Active );
            var renamed = view.Tags[ 1 ].Apply( wrapped.Text, wrapped.Anchor, wrapped.Active, "strong" );
            Check( renamed.Text.Contains( "<strong>After</strong>" ) && renamed.Anchor > renamed.Active );
            var restored = view.Tags[ 2 ].Apply( renamed.Text, renamed.Anchor, renamed.Active, null );
            Check( restored.Text == draft && restored.Active == start && restored.Anchor == start + "After".Length );
            Check( !session.HasDrafts );
        } );

        // #646. Only an open writable stylesheet can take the CSS formatting path, never Clean HTML or a tag edit.
        await WithEditor( "CSS formatting follows the active revision buffer without changing stylesheet bytes",
            async ( view, session ) =>
        {
            const string css = "page.css";
            var book = session.Project.After!;
            var bytes = "p { color: red; }"u8.ToArray();
            book.Resources.Add( css, [ .. bytes ] );
            session.Workspace.ActivePath = css;
            Check( view.Router.Unavailable( "format-source" ) is not null && session.Buffers.Count == 0 );
            var draft = session.Open( BookSide.Revision, css );
            await view.Execute( "format-source", "source-format-options" );
            Check( view.Transforms is [ "format", "configure" ] );
            Check( view.Router.Unavailable( "clean-html" ) == "sr SelectAWritableRevisionXHTMLResourceFirst" );
            Check( view.Router.Unavailable( "source-wrap" ) == "sr SelectWritableRevisionXHTMLInCodeOrSplitFirst" );
            view.Pdf = true;
            Check( view.Router.Unavailable( "source-format-options" ) is not null );
            Check( !draft.Modified && book.Resources[ css ].AsSpan().SequenceEqual( bytes ) );
        } );

        // #646, #648 and TD-84. The disabled reason follows the active surface and the current invalid draft.
        await WithEditor( "Only a writable Revision accepts transforms and tag edits require a visible code editor",
            async ( view, session ) =>
        {
            const string select = "sr SelectAWritableRevisionXHTMLResourceFirst";
            const string code = "sr SelectWritableRevisionXHTMLInCodeOrSplitFirst";
            session.Workspace.Editor = EditorView.Design;
            Check( await view.Router.ExecuteAsync( "source-wrap" ) == code );
            Check( view.Router.Unavailable( "clean-html" ) is null );
            session.Workspace.Editor = EditorView.Split;
            view.Visible = false;
            Check( view.Router.Unavailable( "source-unwrap" ) == code );
            view.Visible = true;
            view.Pdf = true;
            Check( view.Router.Unavailable( "source-rename" ) == code );
            Check( await view.Router.ExecuteAsync( "format-source" ) == select );
            view.Pdf = false;
            session.Workspace.ActiveSide = BookSide.Original;
            Check( view.Router.Unavailable( "clean-html" ) == select );
            session.Workspace.ActiveSide = BookSide.Revision;
            var buffer = session.Open( BookSide.Revision, Path );
            buffer.Update( "<html" );
            Check( await view.Router.ExecuteAsync( "source-rename" ) == "sr FixTheInvalidSourceDraftBeforeChangingStructure" );
            Check( await view.Router.ExecuteAsync( "clean-html" ) == "sr FixTheInvalidSourceDraftBeforeTransformingIt" );
            Check( buffer.Draft == "<html" && view.Tags.Count == 0 && view.Transforms.Count == 0 );
            buffer.Discard();
            Check( view.Router.Unavailable( "source-wrap" ) is null );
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

        internal bool Pdf { get; set; }
        internal string? SelectionError { get; set; }
        internal Task Cleanup { get; set; } = Task.CompletedTask;
        internal List<string> Transforms { get; } = [];
        internal List<SourceTagEdit> Tags { get; } = [];

        internal Editor( SessionScope<EditingSession> scope )
        {
            var view = scope.Find<SourceEditingSession>();
            SourceCommands commands = new( () => view, ( _, path ) => Visible && path == Path, () => Folds, key => "sr " + key );
            commands.Register( Router, Actions.Add, Navigate, Search );
            SourceTransformCommands transforms = new( () => view, () => Pdf, ( _, path ) => Visible && path == Path, () => SelectionError, key => "sr " + key );
            transforms.Register( Router,
                new( () => Record( "format" ),
                    () => Record( "configure" ),
                    () => Record( "clean" ),
                    () => Record( "choose" ),
                    Transforms.Add,
                    edit =>
                {
                    Tags.Add( edit );
                    return Task.CompletedTask;
                } ) );
        }

        internal async Task Execute( params string[] ids )
        {
            foreach ( var id in ids )
            {
                Check( await Router.ExecuteAsync( id ) is null, id );
            }
        }

        private Task Record( string action )
        {
            Transforms.Add( action );
            return action == "clean" ? Cleanup : Task.CompletedTask;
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
