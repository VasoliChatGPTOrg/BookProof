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
