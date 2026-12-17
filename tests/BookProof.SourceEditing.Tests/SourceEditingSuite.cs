using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.Modules;
using Xunit;

namespace Vipl.BookProof.SourceEditing.Tests;

public sealed partial class SourceEditingSuite : BookFixtureSuite
{
    private const string Path = "first.xhtml";
    // #654. Detection uses only the selection, accepts either direction and abstains for mixed scripts.
    [ Fact( DisplayName = "Language detection ignores text outside the selection and declines conflicting evidence" ) ]
    public void DetectsSelectionLanguage()
    {
        const string text = "the and that this with from";
        // #654 and 7706010a. Selection offsets refer to a full XHTML buffer, including its namespace.
        const string prefix = "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Book</title></head><body><p>";
        const string source = prefix + text + " сам смо</p></body></html>";
        var start = prefix.Length;
        var end = start + text.Length;
        var detected = SourceLanguageDetection.Inspect( source, end, start, ct: TestContext.Current.CancellationToken );
        Assert.True( detected == new DetectedLanguage( "en", LanguageEvidence.Strong ) );
        Assert.True( SourceLanguageDetection.Inspect( source, start, source.IndexOf( '<', start ), ct: TestContext.Current.CancellationToken ).Evidence == LanguageEvidence.MixedScripts );
        Assert.True( SourceLanguageDetection.Inspect( source, start, start, ct: TestContext.Current.CancellationToken ).Evidence == LanguageEvidence.Insufficient );
    }

    // #646 and #632. Keep exact IDs and await the active editor's navigation, including local references (5d28a33c).
    [ Fact( DisplayName = "Source routing keeps navigation pending and rejects unknown suffixes" ) ]
    public async Task RoutesNavigation()
    {
        await using var host = ModuleComposition.Build( new ServiceCollection(), [ new SourceEditingModule() ] );
        var factory = host.GetRequiredService<IServiceScopeFactory>();
        await WithEditor( factory,
            async ( view, _ ) =>
        {
            var router = view.Router;
            Assert.True( SourceCommands.Definitions.Length == 9 );
            foreach ( var item in SourceCommands.Definitions )
            {
                Assert.True( router.HasHandler( item.Id ) && !router.HasHandler( item.Id + "-absent" ) );
            }

            TaskCompletionSource ready = new();
            view.Navigation = ready.Task;
            var pending = router.ExecuteAsync( "source-open-reference" );
            Assert.True( !pending.IsCompleted && view.Actions is [ SourceAction.OpenReference ] );
            ready.SetResult();
            Assert.True( await pending is null );
            await view.Execute( "source-match-tag", "source-match-bracket", "source-go-line" );
            Assert.True( view.Actions is [ SourceAction.OpenReference, SourceAction.MatchTag, SourceAction.MatchBracket, SourceAction.GoToLine ] );
        } );
    }

    // #646 and #648. A read-only Original allows Find but never Replace. Focus and disposal belong to one view.
    [ Fact( DisplayName = "Checking source availability never opens a draft or borrows another window's editor" ) ]
    public async Task ChecksAvailabilityWithoutOpeningDraft()
    {
        await using var host = ModuleComposition.Build( new ServiceCollection(), [ new SourceEditingModule() ] );
        var factory = host.GetRequiredService<IServiceScopeFactory>();
        var session = await CodeSession();
        using var first = new SessionScope<EditingSession>( factory, session );
        using var second = new SessionScope<EditingSession>( factory, session );
        var owner = new Editor( first );
        var other = new Editor( second )
        {
            Visible = false
        };
        Assert.True( owner.Router.Unavailable( "source-replace" ) is null );
        Assert.True( other.Router.Unavailable( "source-find" ) == "sr UseCodeOrSplitInATextualBookResource" );
        Assert.True( session.Buffers.Count == 0 );
        Assert.True( await owner.Router.ExecuteAsync( "source-replace" ) is null );
        first.Dispose();
        Assert.True( await owner.Router.ExecuteAsync( "source-find" ) == "sr WorkspaceNotIncluded" );
        // #646 and #648. The former window cannot open a preview or mutate the scope after disposal.
        Assert.True( await owner.Router.ExecuteAsync( "clean-html" ) == "sr WorkspaceNotIncluded" );
        Assert.True( await owner.Router.ExecuteAsync( "scope-current-xhtml" ) == "sr WorkspaceNotIncluded" );
        Assert.True( owner.Transforms.Count == 0 );
        Assert.True( owner.Searches is [ true ] );
        other.Visible = true;
        session.SetBook( BookSide.Original, await ChapterBook( ( Path, "<p>Before</p>" ) ) );
        session.Workspace.Editor = EditorView.Design;
        Assert.True( other.Router.Unavailable( "source-go-line" ) is not null );
        session.Workspace.Editor = EditorView.Split;
        Assert.True( await other.Router.ExecuteAsync( "source-replace" ) == "sr ThisSourceIsReadOnlyUseFindToInspect" );
        Assert.True( await other.Router.ExecuteAsync( "source-find" ) is null && other.Searches is [ false ] );
        Assert.True( session.Buffers.Count == 0 );
    }

    // #646 and #648. A removed resource must stop accepting navigation before the next session notification.
    [ Fact( DisplayName = "A resource change invalidates the previous source description at the same path" ) ]
    public async Task InvalidatesDescription()
    {
        await using var host = ModuleComposition.Build( new ServiceCollection(), [ new SourceEditingModule() ] );
        var factory = host.GetRequiredService<IServiceScopeFactory>();
        await WithEditor( factory,
            async ( view, session ) =>
        {
            var resources = session.Project.After!.Resources;
            var bytes = resources[ Path ];
            const string match = "source-match-tag";
            Assert.True( view.Router.Unavailable( match ) is null );
            Assert.True( resources.Remove( Path ) );
            Assert.True( await view.Router.ExecuteAsync( match ) is not null && view.Actions.Count == 0 );
            resources.Add( Path, bytes );
            Assert.True( view.Router.Unavailable( match ) is null );
            session.SetBook( BookSide.Revision, await ChapterBook( ( "replacement.xhtml", "<p>New</p>" ) ) );
            session.Workspace.ActivePath = Path;
            session.Workspace.Editor = EditorView.Code;
            Assert.True( view.Router.Unavailable( match ) is not null );
        } );
    }

    // #646. Fold commands use live analysis and retain the refusal order from e66726d5, independently of navigation.
    [ Fact( DisplayName = "Only a current fold analysis with regions can change the source view" ) ]
    public async Task VerifiesFolds()
    {
        await using var host = ModuleComposition.Build( new ServiceCollection(), [ new SourceEditingModule() ] );
        var factory = host.GetRequiredService<IServiceScopeFactory>();
        await WithEditor( factory,
            async ( view, _ ) =>
        {
            var router = view.Router;
            const string toggle = "source-toggle-fold";
            Assert.True( router.Unavailable( toggle ) == "sr EnableFoldingInCodeAndSplitPreferencesForThis" );
            view.Folds = new( false, false, "analysis failed" );
            Assert.True( await router.ExecuteAsync( toggle ) == "analysis failed" && router.Unavailable( "source-go-line" ) is null );
            view.Folds = new( false, false, null );
            Assert.True( router.Unavailable( toggle ) == "sr SourceFoldingIsRefreshingRetryShortly" );
            view.Folds = new( true, false, null );
            Assert.True( router.Unavailable( toggle ) == "sr ThisSourceHasNoCompleteMultilineFoldableRegions" );
            view.Folds = new( true, true, null );
            await view.Execute( toggle, "source-collapse-folds", "source-expand-folds" );
            Assert.True( view.Actions is [ SourceAction.ToggleFold, SourceAction.CollapseFolds, SourceAction.ExpandFolds ] );
        } );
    }

    // #646 and #277 (46064a95). Scope follows the live content selection, while formatting can start without a buffer.
    [ Fact( DisplayName = "Source transforms share the exact palette order and block stale scope choices" ) ]
    public async Task RegistersTransforms()
    {
        await using var host = ModuleComposition.Build( new ServiceCollection(), [ new SourceEditingModule() ] );
        var factory = host.GetRequiredService<IServiceScopeFactory>();
        await WithEditor( factory,
            async ( view, session ) =>
        {
            var ids = SourceTransformCommands.Formatting.Concat( SourceTransformCommands.Tags ).Concat( SourceTransformCommands.Options ).Select( command => command.Id ).ToArray();
            Assert.True( ids.SequenceEqual( [ "format-source", "source-scope", "clean-html", "source-wrap", "source-unwrap", "source-rename", "source-format-options" ] ) );
            foreach ( var id in ids )
            {
                Assert.True( view.Router.HasHandler( id ) && !view.Router.HasHandler( id + "-absent" ) );
                Assert.True( view.Router.Unavailable( id ) is null );
            }

            Assert.True( session.Buffers.Count == 0 );
            TaskCompletionSource confirm = new();
            view.Cleanup = confirm.Task;
            var pending = view.Router.ExecuteAsync( "clean-html" );
            Assert.True( !pending.IsCompleted );
            confirm.SetResult();
            Assert.True( await pending is null );
            await view.Execute( "format-source", "source-format-options", "source-scope", "scope-source-selection", "scope-source-book", "scope-current-xhtml" );
            Assert.True( view.Transforms is [ "clean", "format", "configure", "choose", "scope-source-selection", "scope-source-book", "scope-current-xhtml" ] );
            view.SelectionError = "no selection";
            Assert.True( await view.Router.ExecuteAsync( "scope-source-book" ) == view.SelectionError );
            Assert.True( view.Router.Unavailable( "source-scope" ) == view.SelectionError );
            Assert.True( view.Transforms.Count == 7 && session.Buffers.Count == 0 );
        } );
    }

    // Introduced by 464488f1 "Add conservative source wrap unwrap and rename commands" (no issue cited): structural
    // source commands preserve ranges, identities and Unicode and reject unsafe boundaries.
    // #646 and 464488f1. Each structural operation maps both ends of a reverse selection, even after the tag changes length.
    [ Fact( DisplayName = "Source tag edits keep the reverse range and leave the buffer transaction to the editor" ) ]
    public async Task KeepsReverseSelection()
    {
        await using var host = ModuleComposition.Build( new ServiceCollection(), [ new SourceEditingModule() ] );
        var factory = host.GetRequiredService<IServiceScopeFactory>();
        await WithEditor( factory,
            async ( view, session ) =>
        {
            var draft = session.Open( BookSide.Revision, Path ).Draft;
            var start = draft.IndexOf( "After", StringComparison.Ordinal );
            await view.Execute( "source-wrap", "source-rename", "source-unwrap" );
            Assert.True( view.Tags is [ { Prompt: SourceTagPrompt.Wrap }, { Prompt: SourceTagPrompt.Rename }, { Prompt: SourceTagPrompt.None } ] );
            var wrapped = view.Tags[ 0 ].Apply( draft, start + "After".Length, start, "em" );
            Assert.True( wrapped.Text.Contains( "<em>After</em>" ) && wrapped.Anchor > wrapped.Active );
            var renamed = view.Tags[ 1 ].Apply( wrapped.Text, wrapped.Anchor, wrapped.Active, "strong" );
            Assert.True( renamed.Text.Contains( "<strong>After</strong>" ) && renamed.Anchor > renamed.Active );
            var restored = view.Tags[ 2 ].Apply( renamed.Text, renamed.Anchor, renamed.Active, null );
            Assert.True( restored.Text == draft && restored.Active == start && restored.Anchor == start + "After".Length );
            Assert.True( !session.HasDrafts );
        } );
    }

    // #646. Only an open writable stylesheet can take the CSS formatting path, never Clean HTML or a tag edit.
    [ Fact( DisplayName = "CSS formatting follows the active revision buffer without changing stylesheet bytes" ) ]
    public async Task FormatsRevisionCss()
    {
        await using var host = ModuleComposition.Build( new ServiceCollection(), [ new SourceEditingModule() ] );
        var factory = host.GetRequiredService<IServiceScopeFactory>();
        await WithEditor( factory,
            async ( view, session ) =>
        {
            const string css = "page.css";
            var book = session.Project.After!;
            var bytes = "p { color: red; }"u8.ToArray();
            book.Resources.Add( css, [ .. bytes ] );
            session.Workspace.ActivePath = css;
            Assert.True( view.Router.Unavailable( "format-source" ) is not null && session.Buffers.Count == 0 );
            var draft = session.Open( BookSide.Revision, css );
            await view.Execute( "format-source", "source-format-options" );
            Assert.True( view.Transforms is [ "format", "configure" ] );
            Assert.True( view.Router.Unavailable( "clean-html" ) == "sr SelectAWritableRevisionXHTMLResourceFirst" );
            Assert.True( view.Router.Unavailable( "source-wrap" ) == "sr SelectWritableRevisionXHTMLInCodeOrSplitFirst" );
            view.Pdf = true;
            Assert.True( view.Router.Unavailable( "source-format-options" ) is not null );
            Assert.True( !draft.Modified && book.Resources[ css ].AsSpan().SequenceEqual( bytes ) );
        } );
    }

    // #646, #648 and TD-84. The disabled reason follows the active surface and the current invalid draft.
    [ Fact( DisplayName = "Only a writable Revision accepts transforms and tag edits require a visible code editor" ) ]
    public async Task RefusesReadOnlyEdits()
    {
        await using var host = ModuleComposition.Build( new ServiceCollection(), [ new SourceEditingModule() ] );
        var factory = host.GetRequiredService<IServiceScopeFactory>();
        await WithEditor( factory,
            async ( view, session ) =>
        {
            const string select = "sr SelectAWritableRevisionXHTMLResourceFirst";
            const string code = "sr SelectWritableRevisionXHTMLInCodeOrSplitFirst";
            session.Workspace.Editor = EditorView.Design;
            Assert.True( await view.Router.ExecuteAsync( "source-wrap" ) == code );
            Assert.True( view.Router.Unavailable( "clean-html" ) is null );
            session.Workspace.Editor = EditorView.Split;
            view.Visible = false;
            Assert.True( view.Router.Unavailable( "source-unwrap" ) == code );
            view.Visible = true;
            view.Pdf = true;
            Assert.True( view.Router.Unavailable( "source-rename" ) == code );
            Assert.True( await view.Router.ExecuteAsync( "format-source" ) == select );
            view.Pdf = false;
            session.Workspace.ActiveSide = BookSide.Original;
            Assert.True( view.Router.Unavailable( "clean-html" ) == select );
            session.Workspace.ActiveSide = BookSide.Revision;
            var buffer = session.Open( BookSide.Revision, Path );
            buffer.Update( "<html" );
            Assert.True( await view.Router.ExecuteAsync( "source-rename" ) == "sr FixTheInvalidSourceDraftBeforeChangingStructure" );
            Assert.True( await view.Router.ExecuteAsync( "clean-html" ) == "sr FixTheInvalidSourceDraftBeforeTransformingIt" );
            Assert.True( buffer.Draft == "<html" && view.Tags.Count == 0 && view.Transforms.Count == 0 );
            buffer.Discard();
            Assert.True( view.Router.Unavailable( "source-wrap" ) is null );
        } );
    }

    // #407, #646 and TD-80. Retire only the outstanding keystroke, even if a manual request replaced it.
    [ Fact( DisplayName = "Disabling automatic completion cancels typing while a newer manual request stays current" ) ]
    public async Task CancelsAutomaticCompletion()
    {
        await using var host = ModuleComposition.Build( new ServiceCollection(), [ new SourceEditingModule() ] );
        var factory = host.GetRequiredService<IServiceScopeFactory>();
        await WithEditor( factory,
            async ( view, session ) =>
        {
            using LatestOperation pending = new();
            using var first = pending.Begin();
            view.Source.TrackTyping( first );
            await view.Execute( "source-auto-complete" );
            Assert.True( first.Token.IsCancellationRequested && session.Workspace.ManualCompletionOnly );
            Assert.True( view.Completion is [ "sr CompletionOnRequestOnly" ] );
            await view.Execute( "source-auto-complete" );
            Assert.True( !session.Workspace.ManualCompletionOnly && view.Completion.Last() == "sr CompletionOfferedWhileTyping" );
            using var older = pending.Begin();
            view.Source.TrackTyping( older );
            using var manual = pending.Begin();
            await view.Execute( "source-auto-complete" );
            Assert.True( manual is { IsCurrent: true, Token.IsCancellationRequested: false } );
            var draft = session.Open( BookSide.Revision, Path );
            draft.Update( "<html" );
            await view.Execute( "source-complete" );
            Assert.True( view.Completion.Last() == "suggest" && draft.Draft == "<html" );
        } );
    }

    // #646. Opening CSS resolves the live revision. Completion never borrows a read-only or hidden editor.
    [ Fact( DisplayName = "Suggestions use a writable editor and opening CSS resolves the current stylesheet without opening drafts" ) ]
    public async Task SuggestsWritableEdits()
    {
        await using var host = ModuleComposition.Build( new ServiceCollection(), [ new SourceEditingModule() ] );
        var factory = host.GetRequiredService<IServiceScopeFactory>();
        await WithEditor( factory,
            async ( view, session ) =>
        {
            const string unavailable = "sr SelectWritableRevisionXHTMLInCodeOrSplitFirst";
            Assert.True( await view.Router.ExecuteAsync( "stylesheet" ) == "sr ThisRevisionHasNoStylesheetResource" );
            var resources = session.Project.After!.Resources;
            resources.Add( "page.css", [ .. "p { color: red; }"u8 ] );
            await view.Execute( "stylesheet" );
            Assert.True( view.Completion is [ "page.css" ] );
            Assert.True( resources.Remove( "page.css" ) && view.Router.Unavailable( "stylesheet" ) is not null );
            view.Pdf = true;
            Assert.True( await view.Router.ExecuteAsync( "source-complete" ) == unavailable );
            view.Pdf = false;
            session.Workspace.ActiveSide = BookSide.Original;
            Assert.True( await view.Router.ExecuteAsync( "source-complete" ) == unavailable );
            Assert.True( view.Completion.Count == 1 && session.Buffers.Count == 0 );
        } );
    }

    // #176 and #646. Menu availability must never create a buffer just to inspect an unopened chapter.
    [ Fact( DisplayName = "Language commands distinguish a live paragraph from the chapter root without opening a draft" ) ]
    public async Task RoutesParagraphLanguage()
    {
        await using var host = ModuleComposition.Build( new ServiceCollection(), [ new SourceEditingModule() ] );
        var factory = host.GetRequiredService<IServiceScopeFactory>();
        await WithEditor( factory,
            async ( view, session ) =>
        {
            var router = view.Router;
            const string element = "element-language";
            const string document = "document-language";
            const string select = "sr SelectARevisionParagraphInDesignOrPlaceThe";
            Assert.True( router.Unavailable( element ) is null && router.Unavailable( document ) is null );
            view.UsesCode = false;
            session.Workspace.Editor = EditorView.Design;
            Assert.True( await router.ExecuteAsync( element ) == select );
            await view.Execute( "language", document );
            Assert.True( view.Languages is [ "menu", "document" ] && session.Buffers.Count == 0 );
            var buffer = session.Open( BookSide.Revision, Path );
            view.Paragraph = new( BookSide.Revision, Path, 0, buffer.Revision );
            await view.Execute( element );
            Assert.True( view.Languages.Last() == "element" );
            buffer.Update( buffer.Draft + "\n" );
            Assert.True( await router.ExecuteAsync( element ) == select && router.Unavailable( document ) is null );
            buffer.Update( "<html" );
            Assert.True( await router.ExecuteAsync( document ) == "sr FixTheActiveXHTMLDraftBeforeChangingItsLanguage" );
            Assert.True( view.Languages.Count == 3 && buffer.Draft == "<html" );
        } );
    }

    // #176 and #646. Keep the inline selection guard and await the active language dialog.
    [ Fact( DisplayName = "Language detection follows the current selection and the editor waits for its own dialog" ) ]
    public async Task AwaitsLanguageDialog()
    {
        await using var host = ModuleComposition.Build( new ServiceCollection(), [ new SourceEditingModule() ] );
        var factory = host.GetRequiredService<IServiceScopeFactory>();
        await WithEditor( factory,
            async ( view, session ) =>
        {
            view.SelectionError = "select";
            Assert.True( await view.Router.ExecuteAsync( "detect-language" ) == "select" && view.Languages.Count == 0 );
            view.SelectionError = null;
            await view.Execute( "detect-language" );
            TaskCompletionSource close = new();
            view.LanguageDialog = close.Task;
            var editing = view.Router.ExecuteAsync( "element-language" );
            Assert.True( !editing.IsCompleted && view.Languages is [ "detect", "element" ] );
            close.SetResult();
            Assert.True( await editing is null );
            view.Pdf = true;
            Assert.True( view.Router.Unavailable( "language" ) == "sr SelectAWritableRevisionXHTMLResourceFirst" );
            view.Pdf = false;
            session.Workspace.ActiveSide = BookSide.Original;
            Assert.True( view.Router.Unavailable( "document-language" ) == "sr SelectAWritableRevisionXHTMLResourceFirst" );
        } );
    }

    private static async Task WithEditor( IServiceScopeFactory factory, Func<Editor, EditingSession, Task> verify )
    {
        var session = await CodeSession();
        using var scope = new SessionScope<EditingSession>( factory, session );
        await verify( new( scope ), session );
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
        internal SourceEditingSession Source { get; }
        internal List<string> Completion { get; } = [];
        internal bool UsesCode { get; set; } = true;
        internal List<string> Languages { get; } = [];
        internal ParagraphSelection? Paragraph { get; set; }
        internal Task LanguageDialog { get; set; } = Task.CompletedTask;

        internal Editor( SessionScope<EditingSession> scope )
        {
            var view = scope.Find<SourceEditingSession>()!;
            Source = view;
            SourceLanguageCommands languages = new( () => view, () => Pdf, () => UsesCode, () => Paragraph, () => SelectionError, key => "sr " + key );
            languages.Register( Router, () => Languages.Add( "menu" ), document => Language( document ? "document" : "element" ), () => Language( "detect" ) );
            SourceCompletionCommands completion = new( () => view, ( _, path ) => Visible && !Pdf && path == Path, key => "sr " + key );
            completion.Register( Router, () => Suggest( "suggest" ), Completion.Add, Suggest );
            SourceCommands commands = new( () => view, ( _, path ) => Visible && path == Path, () => Folds, key => "sr " + key );
            commands.Register( Router, Actions.Add, Navigate, Search );
            SourceTransformCommands transforms = new( () => view, () => Pdf, ( _, path ) => Visible
                && path == Path, () => SelectionError, key => "sr " + key );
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
                Assert.True( await Router.ExecuteAsync( id ) is null, id );
            }
        }

        private Task Language( string action )
        {
            Languages.Add( action );
            return LanguageDialog;
        }

        private Task Suggest( string action )
        {
            Completion.Add( action );
            return Task.CompletedTask;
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
