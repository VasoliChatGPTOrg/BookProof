using Vipl.BookProof.Core;
using Vipl.BookProof.Modules;
using Xunit;

namespace Vipl.BookProof.Reading.Tests;

public sealed partial class ReadingSuite
{
    private sealed record ReadingDeclaration( string Id ) : ICommandDeclaration
    {
        public bool RefreshOnContentChange => true;

        public ContentCommandScope? RequiredContentScope => null;

        public string? MissingHandlerReason => null;
    }

    private static CommandRegistry<ReadingDeclaration> ReadingRouter() => new( () => null,
        () => [ .. BookmarkCommands.Definitions.Concat( AnnotationCommands.Creation ).Concat( AnnotationCommands.Selection ).Select( entry => new ReadingDeclaration( entry.Id ) ) ] );
    // #435, #648 and #655. Identical markers in a replacement EPUB cannot satisfy an older page picker.
    [ Fact( DisplayName = "Page choices are scoped to the book even when the replacement repeats the same page" ) ]
    public async Task PageChoices()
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
        SourcePageCommands commands = new( () => session,
            () => ( session.ActiveBuffer!, 0 ),
            _ =>
        {
            prompts ++;
            return choice.Task;
        },
            ( location, current ) =>
        {
            Assert.True( current() );
            opened.Add( location );
            return Task.CompletedTask;
        },
            messages.Add );
        commands.Register( router, () => null );
        Assert.True( SourcePageCommands.Definitions.All( entry => router.HasHandler( entry.Id ) ) );
        var pending = router.ExecuteAsync( "source-page-go" );
        Assert.Equal( 1, prompts );
        session.SetBook( Revision, replacement );
        session.Open( Revision, Start );
        choice.SetResult( 0 );
        Assert.True( await pending is null && opened.Count == 0 && messages.Count == 1 );
        Assert.True( await router.ExecuteAsync( "source-page-go" ) is null && prompts == 2 );
        Assert.True( opened is [ { Side: Revision, Path: Start, ElementId: "p1" } ] );
    }

    // #435 and #414. The commands start from the document and the place on the screen, whatever document is active. After a jump they start from its mark until the reader moves on.
    [ Fact( DisplayName = "Source pages are counted from the page on the screen and, after a jump, from its mark until the reader moves on" ) ]
    public async Task PagesFromTheScreen()
    {
        var session = new EditingSession();
        session.SetBook( Revision,
            await ChapterBook( ( Start, "<p>One " + Break( 1 ) + "two " + Break( 2 ) + "three</p>" ), ( End, "<p>Four " + Break( 3 ) + "five " + Break( 4 ) + "six</p>" ) ) );
        session.Open( Revision, Start );
        var place = Before( End, "five" );
        List<string?> opened = [];
        SourcePageCommands commands = new( () => session,
            () => place,
            _ => Task.FromResult<int?>( null ),
            Arrive,
            message => Assert.False( string.IsNullOrEmpty( message ) ) );
        var router = ReadingRouter();
        commands.Register( router, () => null );
        await MoveAsync( "source-page-next" );
        await MoveAsync( "source-page-previous" );
        await MoveAsync( "source-page-previous" );
        Assert.Equal( [ "p4", "p3", "p2" ], opened );
        place = Before( End, "six" );
        await MoveAsync( "source-page-previous" );
        Assert.Equal( "p4", opened[ ^ 1 ] );
        return;

        static string Break( int page ) => $"<span id='p{page}' role='doc-pagebreak' aria-label='{page}'></span>";

        // Both marks of a document stand on one screen, so a jump always leaves the beginning at the top.
        Task Arrive( DocumentLocation location, Func<bool> current )
        {
            opened.Add( location.ElementId );
            session.Workspace.ActivePath = location.Path;
            place = Before( location.Path, "<p>" );
            return Task.CompletedTask;
        }

        ( SourceBuffer Buffer, int Offset ) Before( string path, string text )
        {
            var buffer = session.Open( Revision, path );
            return ( buffer, OffsetOf( buffer.Draft, text ) );
        }

        async Task MoveAsync( string command ) => Assert.True( await router.ExecuteAsync( command ) is null );
    }

    // #646, #438 and #632. Only supported swatches may change a saved project. Replaying a limit must not make it dirty.
    [ Fact( DisplayName = "Note margins stop at both limits and only a supported color can change the next mark" ) ]
    public async Task NoteMargins()
    {
        await WithView( async ( session, scope, router ) =>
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
            Assert.True( await router.ExecuteAsync( "annotations-show" ) == "WorkspaceNotIncluded" && state.AnnotationDisplay.Shown );
            view = scope.Find<AnnotationSession>()!;
            var toggle = router.ExecuteAsync( "annotations-show" );
            Assert.True( !toggle.IsCompleted && !state.AnnotationDisplay.Shown );
            pending.SetResult();
            Assert.True( await toggle is null && refreshes == 1 );
            foreach ( var margin in Enum.GetValues<AnnotationMargin>() )
            {
                var id = "annotation-margin-" + margin.ToString().ToLowerInvariant();
                Assert.True( await router.ExecuteAsync( id ) is null && state.AnnotationDisplay.Margin == margin );
            }

            Assert.True( !router.HasHandler( "annotation-margin-other" ) && !router.HasHandler( "annotation-color:purple" ) );
            foreach ( var color in ReadingAnnotations.Colors )
            {
                Assert.True( await router.ExecuteAsync( "annotation-color:" + color ) is null && state.AnnotationDisplay.Color == color );
            }

            var initial = state.AnnotationDisplay.MarginWidth;
            Assert.True( await router.ExecuteAsync( "annotation-margin-wider" ) is null && state.AnnotationDisplay.MarginWidth == initial + 40 );
            await AtLimit( "annotation-margin-wider", AnnotationDisplay.MaximumMarginWidth );
            await AtLimit( "annotation-margin-narrower", AnnotationDisplay.MinimumMarginWidth );
            scope.Dispose();
            Assert.False( view.ChangeDisplay( _ => new() ) );
            return;
            async Task AtLimit( string id, double limit )
            {
                for ( var count = 0; count < 12 && state.AnnotationDisplay.MarginWidth != limit; count ++ )
                {
                    Assert.True( await router.ExecuteAsync( id ) is null );
                }

                Assert.True( state.AnnotationDisplay.MarginWidth == limit );
                var before = ( session.ChangeVersion, refreshes );
                Assert.True( await router.ExecuteAsync( id ) is null && ( session.ChangeVersion, refreshes ) == before );
            }
        } );
    }

    // #646 and #441. A delayed chapter open must not scroll a replacement project that happens to share its path.
    [ Fact( DisplayName = "Reading follows the current spine and retires an old boundary request on project replacement" ) ]
    public async Task CurrentSpine()
    {
        await WithView( async ( session, _, router ) =>
        {
            EditingSession? current = null;
            ReadingNavigationCommands commands = new( () => current, key => key );
            var pending = new TaskCompletionSource( TaskCreationOptions.RunContinuationsAsynchronously );
            var edges = new List<bool>();
            string? status = null;
            var direction = 0;
            var turned = ScreenTurn.Turned;
            var justified = false;
            var breaks = false;
            var clean = false;
            string? oneColumn = null;
            var jumps = 0;
            ReadingActions actions = new( () => Toggle( ref justified ),
                () => Toggle( ref breaks ),
                () => oneColumn,
                OpenChapter,
                ( _, first ) => edges.Add( first ),
                Turn,
                message => status = message,
                () => clean = !clean )
            {
                Go = location =>
                {
                    jumps ++;
                    return OpenChapter( location );
                }
            };
            router.RegisterContentGroup( () => commands.Register( router, actions ) );
            Assert.True( ReadingNavigationCommands.Definitions.All( entry => router.ContentChangeCommands.Contains( entry.Id ) ) );
            Assert.Equal( "WorkspaceNotIncluded", await router.ExecuteAsync( "read-first" ) );
            current = new();
            Assert.Equal( "OpenARevisionEPUBFirst", await router.ExecuteAsync( "read-last" ) );
            current = session;
            Assert.True( await router.ExecuteAsync( "reading-justify" ) is null && justified );
            // #434 and #655. Clean view toggles independently of the saved text alignment.
            Assert.True( await router.ExecuteAsync( "reading-clean" ) is null && clean && justified );
            Assert.True( await router.ExecuteAsync( "reading-clean" ) is null && !clean && justified );
            var old = router.ExecuteAsync( "read-last" );
            Assert.True( !old.IsCompleted && session.Workspace.ActivePath == End );
            current = await Open( BookSide.Original );
            var state = current.Workspace;
            state.ActiveSide = BookSide.Original;
            state.ActivePath = End;
            pending.SetResult();
            Assert.True( await old is null && edges.Count == 0 );
            Assert.True( await router.ExecuteAsync( "read-first" ) is null && state.ActivePath == Start && edges is [ true ] );
            Assert.True( await router.ExecuteAsync( "read-previous-chapter" ) is null && status == "ReadAtFirstChapter" );
            Assert.True( await router.ExecuteAsync( "read-next-chapter" ) is null && state.ActivePath == End );
            Assert.True( await router.ExecuteAsync( "read-next-chapter" ) is null && status == "ReadAtLastChapter" );
            Assert.True( await router.ExecuteAsync( "read-previous-chapter" ) is null && state.ActivePath == Start );
            Assert.True( await router.ExecuteAsync( "read-last" ) is null && state.ActivePath == End && edges is [ true, false ] );

            // #414 ("back/forward navigation history"). Each chapter that opened is a jump, so Back leads out of it. The turns below are none, not even into the next chapter.
            Assert.Equal( 5, jumps );
            turned = ScreenTurn.NotReading;
            Assert.True( await router.ExecuteAsync( "read-previous-screen" ) is null && direction == - 1 && status == "ReadOpenDesignFirst" );
            status = null;
            turned = ScreenTurn.Turned;
            Assert.True( await router.ExecuteAsync( "read-next-screen" ) is null && direction == 1 && status is null && state.ActivePath == End );

            // #414 ("page-turn navigation", "chapter distinct from ... screen"). The screen after the last one of a chapter is the first one of the next chapter,
            // and the screen before the first one is the last one of the chapter before it. The whole book in one view, as Compare shows it, has no such edge
            // between two chapters.
            turned = ScreenTurn.AtEnd;
            state.Mode = WorkMode.Edit;
            Assert.True( await router.ExecuteAsync( "read-next-screen" ) is null && status == "ReadAtLastChapter" && state.ActivePath == End );
            Assert.True( await router.ExecuteAsync( "read-previous-screen" ) is null && state.ActivePath == Start && edges is [ .., false ] && edges.Count == 3 );
            Assert.True( await router.ExecuteAsync( "read-next-screen" ) is null && state.ActivePath == End && edges is [ .., true ] && edges.Count == 4 );
            state.Scope = BookViewScope.EntireEpub;
            status = null;
            Assert.True( await router.ExecuteAsync( "read-previous-screen" ) is null && status == "ReadAtFirstChapter" && state.ActivePath == End && edges.Count == 4 );
            Assert.Equal( 5, jumps );

            // #414 ("optionally break the next column/reading segment at source page boundaries"). One column has nothing to break.
            Assert.True( await router.ExecuteAsync( "reading-break-at-pages" ) is null && breaks && justified );
            oneColumn = "one column";
            Assert.True( await router.ExecuteAsync( "reading-break-at-pages" ) == oneColumn && breaks );
            return;
            static Task Toggle( ref bool value )
            {
                value = !value;
                return Task.CompletedTask;
            }

            Task OpenChapter( DocumentLocation location )
            {
                var workspace = current!.Workspace;
                Assert.Equal( workspace.ActiveSide, location.Side );
                workspace.ActivePath = location.Path;
                workspace.ReadingResources[ location.Side ] = location.Path;
                return pending.Task;
            }

            ScreenTurn Turn( BookSide side, int step )
            {
                Assert.Equal( BookSide.Original, side );
                direction = step;
                return turned;
            }
        } );
    }

    // #646 and #471. These ten declarations predate the move from the shell in 8ee967aa.
    [ Fact( DisplayName = "Reading keeps the stable palette identities, resource keys and icon names" ) ]
    public void PaletteIdentity()
    {
        Assert.True( BookmarkCommands.Definitions is [ ( "bookmark-add", "RibbonAddBookmark", "plus" ), ( "bookmark-remove", "RibbonRemoveBookmark", "trash" ), ( "bookmark-go", "RibbonGoToBookmark", "next" ), ( "bookmark-rename", "RenameBookmark", "edit" ) ] );
        Assert.True( AnnotationCommands.Creation is [ ( "annotate-highlight", "RibbonHighlightText", "text-color" ), ( "annotate-underline", "RibbonUnderlineText", "underline" ), ( "annotate-note", "RibbonAnnotationNote", "plus" ) ] );
        Assert.True( AnnotationCommands.Selection is [ ( "annotation-edit", "RibbonEditAnnotation", "edit" ), ( "annotation-remove", "RibbonRemoveAnnotation", "trash" ), ( "annotation-go", "RibbonGoToAnnotation", "next" ) ] );
    }

    // #646, #648 and #437 (8ee06a55). Ownership can change between a palette refresh and execution.
    [ Fact( DisplayName = "A bookmark command checks the active participant, current row and language on every invocation" ) ]
    public async Task BookmarkParticipant()
    {
        await WithView( async ( session, scope, router ) =>
        {
            BookmarkSession? view = null;
            BookBookmark? selected = null;
            var language = "en";
            var position = false;
            var calls = 0;
            BookmarkCommands commands = new( () => view, () => selected, () => position, key => language + key );
            var ids = commands.Register( router, () => calls ++, () => calls ++, Unexpected, Unexpected );
            Assert.True( ids.Length == 4 && ids.All( id => router.Unavailable( id ) == "enWorkspaceNotIncluded" ) );
            view = scope.Find<BookmarkSession>()!;
            Assert.Equal( "enOpenATextResourceToAddABookmark", await router.ExecuteAsync( "bookmark-add" ) );
            position = true;
            Assert.True( await router.ExecuteAsync( "bookmark-add" ) is null && calls == 1 );
            selected = Mark( view, session.Open( Revision, End ) );
            Assert.True( ids.All( id => router.Unavailable( id ) is null ) );
            session.Workspace.Bookmarks[ 0 ] = selected with
            {
            };
            language = "sr";
            foreach ( var id in ids.Skip( 1 ) )
            {
                Assert.Equal( "srSelectABookmark", await router.ExecuteAsync( id ) );
            }

            selected = session.Workspace.Bookmarks.Single();
            Assert.True( await router.ExecuteAsync( "bookmark-remove" ) is null && calls == 2 );
        } );
    }

    // #646 and #438 (bff53c85). Creating marks and acting on the selected annotation have distinct prerequisites.
    [ Fact( DisplayName = "Annotation tools use their own kind and reject a replaced row even when the ID is unchanged" ) ]
    public async Task AnnotationRow()
    {
        await WithView( async ( session, scope, router ) =>
        {
            AnnotationSession? view = null;
            ReadingAnnotation? selected = null;
            var source = false;
            List<AnnotationKind> created = [];
            AnnotationCommands commands = new( () => view, () => selected, () => null, () => source, key => key );
            var ids = commands.Register( router, kind =>
            {
                created.Add( kind );
                return Task.CompletedTask;
            }, Unexpected, Unexpected, Unexpected );
            Assert.True( ids.Length == 6 && ids.All( id => router.Unavailable( id ) == "WorkspaceNotIncluded" ) );
            view = scope.Find<AnnotationSession>()!;
            Assert.Equal( "SelectTextToAnnotate", await router.ExecuteAsync( "annotate-note" ) );
            source = true;
            foreach ( var id in ids.Take( 3 ) )
            {
                Assert.True( await router.ExecuteAsync( id ) is null );
            }

            Assert.True( created.SequenceEqual( [ AnnotationKind.Highlight, AnnotationKind.Underline, AnnotationKind.Note ] ) );
            selected = await Annotate( view, session.Open( Revision, End ), AnnotationKind.Highlight );
            Assert.True( ids.All( id => router.Unavailable( id ) is null ) );
            session.ChangeAnnotations( session.Workspace.Annotations, [ selected! with
            {
                Note = "Revised"
            } ] );
            foreach ( var id in ids.Skip( 3 ) )
            {
                Assert.Equal( "SelectAnAnnotation", await router.ExecuteAsync( id ) );
            }

            selected = session.Workspace.Annotations.Single();
            Assert.True( ids.All( id => router.Unavailable( id ) is null ) );
        } );
    }

    // #646 and #632 (914ca121). A duplicate exact ID rolls back this group and keeps the existing binding.
    [ Fact( DisplayName = "A duplicate reading handler leaves the previous command available" ) ]
    public async Task DuplicateHandler()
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
            Assert.Fail();
        }
        catch ( InvalidOperationException )
        {
            Assert.True( !router.HasHandler( BookmarkCommands.Add ) && !router.HasHandler( BookmarkCommands.Go ) );
        }

        Assert.True( await router.ExecuteAsync( "bookmark-rename" ) is null && called );
    }

    private async Task WithView( Func<EditingSession, SessionScope<EditingSession>, CommandRegistry<ReadingDeclaration>, Task> exercise )
    {
        var session = await Open();
        using var scope = new SessionScope<EditingSession>( Factory, session );
        await exercise( session, scope, ReadingRouter() );
    }

    private static Task Unexpected() => throw new InvalidOperationException();
}
