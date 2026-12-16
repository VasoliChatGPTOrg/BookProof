using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.Core;
using Vipl.BookProof.Modules;

namespace Vipl.BookProof.Reading.Tests;

internal sealed partial class ReadingSuite
{
    private sealed record ReadingDeclaration( string Id ) : ICommandDeclaration
    {
        public bool RefreshOnContentChange => true;

        public ContentCommandScope? RequiredContentScope => null;

        public string? MissingHandlerReason => null;
    }

    private static CommandRegistry<ReadingDeclaration> ReadingRouter() => new( () => null,
        () => [ .. BookmarkCommands.Definitions.Concat( AnnotationCommands.Creation )
            .Concat( AnnotationCommands.Selection )
            .Select( entry => new ReadingDeclaration( entry.Id ) ) ] );

    private async Task Commands( IServiceScopeFactory factory )
    {
        // #435, #648 and #655. Identical markers in a replacement EPUB cannot satisfy an older page picker.
        await Test( "Page choices are scoped to the book even when the replacement repeats the same page",
            async () =>
        {
            const string chapter = "<p>Opening <span id='p1' role='doc-pagebreak' aria-label='1'></span>words</p>";
            var session = new EditingSession();
            session.SetBook( Revision, await ChapterBook( ( Start, chapter ) ) );
            session.Open( Revision, Start );
            var replacement = await ChapterBook( ( Start, chapter ) );
            var router = ReadingRouter();
            var choice = new TaskCompletionSource<int?>( TaskCreationOptions.RunContinuationsAsynchronously );
            var prompts = 0;
            List<DocumentLocation> opened = [];
            List<string> messages = [];
            SourcePageCommands commands = new( () => session, () => 0, _ =>
            {
                prompts ++;
                return choice.Task;
            },
                ( location, current ) =>
            {
                Check( current() );
                opened.Add( location );
                return Task.CompletedTask;
            }, messages.Add );
            commands.Register( router, () => null );
            Check( SourcePageCommands.Definitions.All( entry => router.HasHandler( entry.Id ) ) );
            var pending = router.ExecuteAsync( "source-page-go" );
            Check( prompts == 1 );
            session.SetBook( Revision, replacement );
            session.Open( Revision, Start );
            choice.SetResult( 0 );
            Check( await pending is null && opened.Count == 0 && messages.Count == 1 );
            Check( await router.ExecuteAsync( "source-page-go" ) is null && prompts == 2 );
            Check( opened is [ { Side: Revision, Path: Start, ElementId: "p1" } ] );
        } );

        // #646, #438 and #632. Only supported swatches may change a saved project. Replaying a limit must not make it dirty.
        await WithView( "Note margins stop at both limits and only a supported color can change the next mark",
            async ( session, scope, router ) =>
        {
            AnnotationSession? view = null;
            AnnotationDisplayCommands display = new( () => view, key => key );
            var refreshes = 0;
            var pending = new TaskCompletionSource( TaskCreationOptions.RunContinuationsAsynchronously );
            display.Register( router, () =>
            {
                refreshes ++;
                return pending.Task;
            } );
            var state = session.Workspace;
            Check( await router.ExecuteAsync( "annotations-show" ) == "WorkspaceNotIncluded" && state.AnnotationDisplay.Shown );
            view = scope.Find<AnnotationSession>()!;
            var toggle = router.ExecuteAsync( "annotations-show" );
            Check( !toggle.IsCompleted && !state.AnnotationDisplay.Shown );
            pending.SetResult();
            Check( await toggle is null && refreshes == 1 );
            foreach ( var margin in Enum.GetValues<AnnotationMargin>() )
            {
                var id = "annotation-margin-" + margin.ToString().ToLowerInvariant();
                Check( await router.ExecuteAsync( id ) is null && state.AnnotationDisplay.Margin == margin );
            }
            Check( !router.HasHandler( "annotation-margin-other" ) && !router.HasHandler( "annotation-color:purple" ) );
            foreach ( var color in ReadingAnnotations.Colors )
            {
                Check( await router.ExecuteAsync( "annotation-color:" + color ) is null && state.AnnotationDisplay.Color == color );
            }

            var initial = state.AnnotationDisplay.MarginWidth;
            Check( await router.ExecuteAsync( "annotation-margin-wider" ) is null && state.AnnotationDisplay.MarginWidth == initial + 40 );
            await AtLimit( "annotation-margin-wider", AnnotationDisplay.MaximumMarginWidth );
            await AtLimit( "annotation-margin-narrower", AnnotationDisplay.MinimumMarginWidth );
            scope.Dispose();
            Check( !view.ChangeDisplay( _ => new() ) );
            return;

            async Task AtLimit( string id, double limit )
            {
                for ( var count = 0; count < 12 && state.AnnotationDisplay.MarginWidth != limit; count ++ )
                {
                    Check( await router.ExecuteAsync( id ) is null );
                }
                Check( state.AnnotationDisplay.MarginWidth == limit );
                var before = ( session.ChangeVersion, refreshes );
                Check( await router.ExecuteAsync( id ) is null && ( session.ChangeVersion, refreshes ) == before );
            }
        } );

        // #646 and #441. A delayed chapter open must not scroll a replacement project that happens to share its path.
        await WithView( "Reading follows the current spine and retires an old boundary request on project replacement",
            async ( session, _, router ) =>
        {
            EditingSession? current = null;
            ReadingNavigationCommands commands = new( () => current, key => key );
            var pending = new TaskCompletionSource( TaskCreationOptions.RunContinuationsAsynchronously );
            var edges = new List<bool>();
            string? status = null;
            var direction = 0;
            var justified = false;
            var clean = false;
            ReadingActions actions = new( Toggle, OpenChapter, ( _, first ) => edges.Add( first ), Scroll, message => status = message, () => clean = !clean );
            router.RegisterContentGroup( () => commands.Register( router, actions ) );
            Check( ReadingNavigationCommands.Definitions.All( entry => router.ContentChangeCommands.Contains( entry.Id ) ) );
            Check( await router.ExecuteAsync( "read-first" ) == "WorkspaceNotIncluded" );
            current = new();
            Check( await router.ExecuteAsync( "read-last" ) == "OpenARevisionEPUBFirst" );
            current = session;
            Check( await router.ExecuteAsync( "reading-justify" ) is null && justified );
            // #434 and #655. Clean view toggles independently of the saved text alignment.
            Check( await router.ExecuteAsync( "reading-clean" ) is null && clean && justified );
            Check( await router.ExecuteAsync( "reading-clean" ) is null && !clean && justified );
            var old = router.ExecuteAsync( "read-last" );
            Check( !old.IsCompleted && session.Workspace.ActivePath == End );
            current = await Open( BookSide.Original );
            var state = current.Workspace;
            state.ActiveSide = BookSide.Original;
            state.ActivePath = End;
            pending.SetResult();
            Check( await old is null && edges.Count == 0 );
            Check( await router.ExecuteAsync( "read-first" ) is null && state.ActivePath == Start && edges is [ true ] );
            Check( await router.ExecuteAsync( "read-previous-chapter" ) is null && status == "ReadAtFirstChapter" );
            Check( await router.ExecuteAsync( "read-next-chapter" ) is null && state.ActivePath == End );
            Check( await router.ExecuteAsync( "read-next-chapter" ) is null && status == "ReadAtLastChapter" );
            Check( await router.ExecuteAsync( "read-previous-chapter" ) is null && state.ActivePath == Start );
            Check( await router.ExecuteAsync( "read-last" ) is null && state.ActivePath == End && edges is [ true, false ] );
            Check( await router.ExecuteAsync( "read-previous-screen" ) is null && direction == - 1 && status == "ReadOpenDesignFirst" );
            status = null;
            Check( await router.ExecuteAsync( "read-next-screen" ) is null && direction == 1 && status is null );
            return;

            Task Toggle()
            {
                justified = !justified;
                return Task.CompletedTask;
            }

            Task OpenChapter( DocumentLocation location )
            {
                var workspace = current!.Workspace;
                Check( location.Side == workspace.ActiveSide );
                workspace.ActivePath = location.Path;
                workspace.ReadingResources[ location.Side ] = location.Path;
                return pending.Task;
            }

            bool Scroll( BookSide side, int step )
            {
                direction = step;
                return side == BookSide.Original && step > 0;
            }
        } );

        // #646 and #471. These ten declarations predate the move from the shell in 8ee967aa.
        await Test( "Reading keeps the stable palette identities, resource keys and icon names",
            () =>
        {
            Check( BookmarkCommands.Definitions is [
                ( "bookmark-add", "RibbonAddBookmark", "plus" ),
                ( "bookmark-remove", "RibbonRemoveBookmark", "trash" ),
                ( "bookmark-go", "RibbonGoToBookmark", "next" ),
                ( "bookmark-rename", "RenameBookmark", "edit" )
            ] );
            Check( AnnotationCommands.Creation is [
                ( "annotate-highlight", "RibbonHighlightText", "text-color" ),
                ( "annotate-underline", "RibbonUnderlineText", "underline" ),
                ( "annotate-note", "RibbonAnnotationNote", "plus" )
            ] );
            Check( AnnotationCommands.Selection is [
                ( "annotation-edit", "RibbonEditAnnotation", "edit" ),
                ( "annotation-remove", "RibbonRemoveAnnotation", "trash" ),
                ( "annotation-go", "RibbonGoToAnnotation", "next" )
            ] );
            return Task.CompletedTask;
        } );

        // #646, #648 and #437 (8ee06a55). Ownership can change between a palette refresh and execution.
        await WithView( "A bookmark command checks the active participant, current row and language on every invocation",
            async ( session, scope, router ) =>
        {
            BookmarkSession? view = null;
            BookBookmark? selected = null;
            var language = "en";
            var position = false;
            var calls = 0;
            BookmarkCommands commands = new( () => view, () => selected, () => position, key => language + key );
            var ids = commands.Register( router, () => calls ++, () => calls ++, Unexpected, Unexpected );
            Check( ids.Length == 4 && ids.All( id => router.Unavailable( id ) == "enWorkspaceNotIncluded" ) );
            view = scope.Find<BookmarkSession>()!;
            Check( await router.ExecuteAsync( "bookmark-add" ) == "enOpenATextResourceToAddABookmark" );
            position = true;
            Check( await router.ExecuteAsync( "bookmark-add" ) is null && calls == 1 );
            selected = Mark( view, session.Open( Revision, End ) );
            Check( ids.All( id => router.Unavailable( id ) is null ) );
            session.Workspace.Bookmarks[ 0 ] = selected with
            {
            };
            language = "sr";
            foreach ( var id in ids.Skip( 1 ) )
            {
                Check( await router.ExecuteAsync( id ) == "srSelectABookmark" );
            }
            selected = session.Workspace.Bookmarks.Single();
            Check( await router.ExecuteAsync( "bookmark-remove" ) is null && calls == 2 );
        } );

        // #646 and #438 (bff53c85). Creating marks and acting on the selected annotation have distinct prerequisites.
        await WithView( "Annotation tools use their own kind and reject a replaced row even when the ID is unchanged",
            async ( session, scope, router ) =>
        {
            AnnotationSession? view = null;
            ReadingAnnotation? selected = null;
            var source = false;
            List<AnnotationKind> created = [];
            AnnotationCommands commands = new( () => view, () => selected, () => source, key => key );
            var ids = commands.Register( router, kind =>
            {
                created.Add( kind );
                return Task.CompletedTask;
            }, Unexpected, Unexpected, Unexpected );
            Check( ids.Length == 6 && ids.All( id => router.Unavailable( id ) == "WorkspaceNotIncluded" ) );
            view = scope.Find<AnnotationSession>()!;
            Check( await router.ExecuteAsync( "annotate-note" ) == "SelectTextToAnnotate" );
            source = true;
            foreach ( var id in ids.Take( 3 ) )
            {
                Check( await router.ExecuteAsync( id ) is null );
            }
            Check( created.SequenceEqual( [ AnnotationKind.Highlight, AnnotationKind.Underline, AnnotationKind.Note ] ) );
            selected = await Annotate( view, session.Open( Revision, End ), AnnotationKind.Highlight );
            Check( ids.All( id => router.Unavailable( id ) is null ) );
            session.ChangeAnnotations( session.Workspace.Annotations, [ selected! with
            {
                Note = "Revised"
            } ] );
            foreach ( var id in ids.Skip( 3 ) )
            {
                Check( await router.ExecuteAsync( id ) == "SelectAnAnnotation" );
            }
            selected = session.Workspace.Annotations.Single();
            Check( ids.All( id => router.Unavailable( id ) is null ) );
        } );

        // #646 and #632 (914ca121). A duplicate exact ID rolls back this group and keeps the existing binding.
        await Test( "A duplicate reading handler leaves the previous command available",
            async () =>
        {
            var router = ReadingRouter();
            var called = false;
            router.Register( BookmarkCommands.Rename, () => called = true );
            BookmarkCommands commands = new( () => null, () => null, () => false, key => key );
            try
            {
                commands.Register( router, () =>
                {
                }, () =>
                {
                }, Unexpected, Unexpected );
                Check( false );
            }
            catch ( InvalidOperationException )
            {
                Check( !router.HasHandler( BookmarkCommands.Add ) && !router.HasHandler( BookmarkCommands.Go ) );
            }
            Check( await router.ExecuteAsync( "bookmark-rename" ) is null && called );
        } );
        return;

        Task WithView( string name, Func<EditingSession, SessionScope<EditingSession>, CommandRegistry<ReadingDeclaration>, Task> exercise ) =>
            Test( name,
                async () =>
        {
            var session = await Open();
            using var scope = new SessionScope<EditingSession>( factory, session );
            await exercise( session, scope, ReadingRouter() );
        } );

        static Task Unexpected() => throw new InvalidOperationException();
    }
}
