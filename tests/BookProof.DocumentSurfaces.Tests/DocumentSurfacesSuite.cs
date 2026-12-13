using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.Core;
using Vipl.BookProof.Modules;
using Vipl.BookProof.TestFixtures;

namespace Vipl.BookProof.DocumentSurfaces.Tests;

internal sealed class DocumentSurfacesSuite : BookFixtureSuite
{
    private const BookSide Side = BookSide.Revision;
    private static readonly DocumentLocation First = new( Side, "first.xhtml" );
    private static readonly DocumentLocation Second = new( Side, "second.xhtml" );
    private static readonly DocumentLocation Third = new( Side, "third.xhtml" );

    internal async Task<int> RunAsync()
    {
        await using var host = ModuleComposition.Build( new ServiceCollection(), [ new DocumentSurfacesModule() ] );
        var factory = host.GetRequiredService<IServiceScopeFactory>();

        // #619 (8d5b1e7c). Design may keep a stale selected tab. Compare displays book sides instead of document locations.
        await WithTabs( "Adjacent tabs wrap from the active document and fall back to the selected book in Compare",
            ( view, state ) =>
        {
            DocumentLocation?[] tabs = [ First, Second, Third ];
            state.ActivePath = Third.Path;
            Check( view.Adjacent( tabs, 0, 1 ) == 0 );
            Check( view.Adjacent( tabs, 0, - 1 ) == 1 );
            state.ActivePath = First.Path;
            Check( view.Adjacent( tabs, 2, - 1 ) == 2 );
            state.Mode = WorkMode.Compare;
            Check( view.Adjacent( [ null, null ], 1, 1 ) == 0 );
            Check( view.Adjacent( [ null ], 0, 1 ) is null );
            Check( !view.CanMove( First, 1 ) );
            return Task.CompletedTask;
        } );

        // ce1b8628 and #646. A book whose strip was never shown can be reordered independently.
        await WithTabs( "The first move initializes an unseen strip without reopening an explicitly empty one",
            ( view, state ) =>
        {
            state.OpenDocuments.Remove( Side );
            state.ActivePath = null;
            Check( !view.CanMove( Second, - 1 ) && !state.OpenDocuments.ContainsKey( Side ) );
            state.Mode = WorkMode.Compare;
            Check( view.Reorder( Second, 0, false, () => Check( state.OpenDocuments[ Side ].Count == 3 ) ) == 0 );
            Check( state.OpenDocuments[ Side ].SequenceEqual( [ Second.Path, First.Path, Third.Path ] ) );
            state.OpenDocuments[ Side ].Clear();
            Check( view.Reorder( Second, 0, false, () => Check( false ) ) is null );
            Check( state.OpenDocuments[ Side ].Count == 0 );
            return Task.CompletedTask;
        } );

        // #577 and #584. Keep pin order when moving by keyboard or dropping on an absolute position.
        await WithTabs( "A reordered tab stays in the unpinned part of the strip",
            ( view, state ) =>
        {
            state.PinnedDocuments[ Side ] = [ First.Path ];
            var captures = 0;
            Check( view.Reorder( First, 1, true, Capture ) is null );
            Check( view.Reorder( Third, 0, false, Capture ) is null );
            Check( view.Reorder( Second, - 1, true, Capture ) is null );
            Check( captures == 0 && view.CanMove( Second, 1 ) );
            Check( view.Reorder( Second, 1, true, Capture ) == 2 );
            Check( state.OpenDocuments[ Side ].SequenceEqual( [ First.Path, Third.Path, Second.Path ] ) );
            Check( view.Reorder( Second, 1, false, Capture ) == 1 && captures == 2 );
            Check( state.PinnedDocuments[ Side ].Single() == First.Path );
            Check( view.Reorder( Third, 1, false, () => state.PinnedDocuments[ Side ].Add( Second.Path ) ) is null );
            Check( state.OpenDocuments[ Side ].SequenceEqual( [ First.Path, Second.Path, Third.Path ] ) );
            return Task.CompletedTask;
            void Capture() => captures ++;
        } );

        // #646, #632 and #604. Only the six stable IDs route. A PDF has no document to pin or close.
        await WithTabs( "The shared router dispatches document actions only to the current view",
            async ( view, state ) =>
        {
            var count = 1;
            var pdf = false;
            DocumentTabCommands commands = new( () => view, () => count, () => pdf, key => "sr " + key );
            CommandRegistry<ICommandDeclaration> router = new( () => null, () => [] );
            List<int> directions = [];
            List<DocumentLocation> closed = [];
            List<DocumentLocation> pinned = [];
            commands.Register( router, Select, Move, tab => Record( closed, tab ), tab => Record( pinned, tab ) );
            foreach ( var entry in DocumentTabCommands.Navigation.Concat( DocumentTabCommands.Pinning ) )
            {
                Check( router.HasHandler( entry.Id ) && !router.HasHandler( entry.Id + "-unknown" ) );
            }
            Check( await router.ExecuteAsync( "next-document-tab" ) == "sr OpenAnotherDocumentToSwitchTabs" );
            count = 3;
            Check( await router.ExecuteAsync( "previous-document-tab" ) is null && directions is [ - 1 ] );
            Check( await router.ExecuteAsync( "next-document-tab" ) is null && directions is [ - 1, 1 ] );
            state.ActivePath = Second.Path;
            Check( await router.ExecuteAsync( "move-tab-left" ) is null );
            Check( await router.ExecuteAsync( "move-tab-right" ) is null );
            Check( directions is [ - 1, 1, - 1, 1 ] );
            state.PinnedDocuments[ Side ] = [ First.Path ];
            Check( await router.ExecuteAsync( "move-tab-left" ) == "sr MoveOnlyBetweenUnpinnedTabs" && directions.Count == 4 );
            pdf = true;
            Check( await router.ExecuteAsync( "pin-document-tab" ) == "sr SelectAnOpenBookDocumentToReorder" );
            Check( await router.ExecuteAsync( "close-document" ) == "sr SelectAnOpenBookDocumentToClose" );
            pdf = false;
            Check( await router.ExecuteAsync( "pin-document-tab" ) is null && pinned.Single() == Second );
            state.ActivePath = Third.Path;
            Check( await router.ExecuteAsync( "close-document" ) is null && closed.Single() == Third );
            view.Dispose();
            Check( router.Unavailable( "next-document-tab" ) == "sr WorkspaceNotIncluded" );
            Check( view.Reorder( Second, 1, true, () => Check( false ) ) is null );
            return;

            Task Select( int direction )
            {
                directions.Add( direction );
                return Task.CompletedTask;
            }

            Task Move( DocumentLocation location, int direction )
            {
                Check( location == Second );
                return Select( direction );
            }

            static Task Record( List<DocumentLocation> targets, DocumentLocation tab )
            {
                targets.Add( tab );
                return Task.CompletedTask;
            }
        } );
        return Complete();

        Task WithTabs( string name, Func<DocumentSurfacesSession, WorkspaceState, Task> verify ) => Test( name,
            async () =>
        {
            var book = await ChapterBook( ( First.Path, "<p>A</p>" ), ( Second.Path, "<p>B</p>" ), ( Third.Path, "<p>C</p>" ) );
            var session = new EditingSession();
            session.SetBook( Side, book );
            session.Workspace.Mode = WorkMode.Edit;
            session.Workspace.OpenDocumentPathsFor( Side, book );
            using var scope = new SessionScope<EditingSession>( factory, session );
            await verify( scope.Find<DocumentSurfacesSession>()!, session.Workspace );
            Check( session is { CanUndo: false, Buffers.Count: 0 } );
        } );
    }
}
