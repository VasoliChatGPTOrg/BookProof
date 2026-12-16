using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.Core;
using Vipl.BookProof.Core.Localization;
using Vipl.BookProof.Modules;
using Vipl.BookProof.TestFixtures;

namespace Vipl.BookProof.EpubStructure.Tests;

internal sealed partial class EpubStructureSuite : BookFixtureSuite
{
    private const string First = "first.xhtml";
    private const string Last = "last.xhtml";
    private const string Extra = "appendix.xhtml";

    internal async Task<int> RunAsync()
    {
        await ResourceReplacements();

        await MetadataEditing();

        await ManifestChecks();

        await BookStructureChecks();

        await DomStructure();

        await using var host = ModuleComposition.Build( new ServiceCollection(), [ new EpubStructureModule() ] );
        var factory = host.GetRequiredService<IServiceScopeFactory>();

        // #646, #471 and #632. Contents and the page list follow the navigation document. The structure overview (#463)
        // follows the package rule instead, so a book without a navigation document can still show its structure.
        await Test( "Contents commands follow the navigation document and the overview follows the package",
            async () =>
        {
            var navigation = "no navigation document";
            string? package = null;
            string? action = null;
            ContentsCommands commands = new( () => navigation, () => package );
            CommandRegistry<ICommandDeclaration> router = new( () => null, () => [] );
            string[] contents = [ "toc", "generate-toc", "page-list" ];
            commands.Register( router, new( Record( contents[ 0 ] ), Record( contents[ 1 ] ), Record( contents[ 2 ] ), Record( ContentsCommands.Overview ) ) );
            Check( contents.All( id => router.Unavailable( id ) == navigation ) );
            Check( await router.ExecuteAsync( "toc" ) == navigation && action is null );
            Check( await router.ExecuteAsync( "structure-overview" ) is null && action == "structure-overview" );
            package = "package draft";
            navigation = null;
            Check( router.Unavailable( "structure-overview" ) == package );
            foreach ( var id in contents )
            {
                Check( await router.ExecuteAsync( id ) is null && action == id );
            }
            return;

            Func<Task> Record( string id ) => () =>
            {
                action = id;
                return Task.CompletedTask;
            };
        } );

        // #39 (fe7d0cf7) and #646. Editing the spine is one Core transaction per action, independent of the tree control.
        // #646, #471 and #632. EpubStructure owns the package rule that the host applied to metadata, the cover and the
        // manifest: an editable EPUB revision first, then no pending draft of its package document.
        await Test( "Package commands need an EPUB revision and refuse while its package document has a draft",
            async () =>
        {
            EditingSession session = new();
            var executed = 0;
            PackageCommands commands = new( () => session, key => "sr" + key );
            CommandRegistry<ICommandDeclaration> router = new( () => null, () => [] );
            string[] ids = [ "metadata", "book-cover", "edit-manifest" ];
            commands.Register( router, new( Count, Count, Count ) );
            Check( ids.All( id => router.Unavailable( id ) == "srOpenAnEPUBRevisionToEditItsMetadata" ) );
            var book = await TwoChapters();
            session.SetBook( BookSide.Revision, book );
            foreach ( var id in ids )
            {
                Check( await router.ExecuteAsync( id ) is null );
            }
            Check( executed == ids.Length );
            var package = session.Open( BookSide.Revision, book.PackagePath! );
            session.UpdateDraft( package, package.Draft + "\n" );
            Check( ids.All( id => router.Unavailable( id ) == "srApplyOrDiscardThePackageDraftFirst" ) );
            Check( await router.ExecuteAsync( "metadata" ) == commands.Unavailable() && executed == ids.Length );
            return;

            Task Count()
            {
                executed ++;
                return Task.CompletedTask;
            }
        } );

        await WithRevision( "Add follows the selected spine item and moving, renaming and removing each undo separately",
            async ( view, session ) =>
        {
            var path = First;
            var reply = Extra;
            Check( await Change( EpubFileAction.Add ) == new EpubFileChange( Extra ) );
            Check( Spine() is [ First, Extra, Last ] );
            path = Extra;
            await Change( EpubFileAction.MoveUp );
            Check( Spine() is [ Extra, First, Last ] );
            await Change( EpubFileAction.MoveDown );
            Check( Spine() is [ First, Extra, Last ] );
            reply = "middle.xhtml";
            Check( await Change( EpubFileAction.Rename ) == new EpubFileChange( reply, Extra ) );
            path = reply;
            await Change( EpubFileAction.Remove );
            Check( Spine() is [ First, Last ] && !session.Project.After!.Resources.ContainsKey( reply ) );
            await session.UndoAsync();
            Check( Spine() is [ First, "middle.xhtml", Last ] );
            await session.UndoAsync();
            Check( Spine() is [ First, Extra, Last ] );
            return;

            string[] Spine() => [ .. session.Project.After!.Documents.Select( document => document.Path ) ];

            Task<EpubFileChange?> Change( EpubFileAction action ) => view.ChangeAsync( action,
                () => path,
                name =>
            {
                Check( name == ( action == EpubFileAction.Add ? null : path ) );
                return Task.FromResult<( string, string? )?>( ( reply, "Appendix" ) );
            } );
        } );

        // #39 and #648. A same-path replacement, moving the selection or changing a draft invalidates a naming request.
        await WithRevision( "A delayed name cannot edit a different revision, selection or draft",
            async ( view, session ) =>
        {
            var path = First;
            var revision = await TwoChapters();
            await CheckLateReplyAsync( EpubFileAction.Add, () => session.SetBook( BookSide.Revision, revision ) );
            await CheckLateReplyAsync( EpubFileAction.Rename, () => path = Last );
            var draft = session.Open( BookSide.Revision, Last );
            await CheckLateReplyAsync( EpubFileAction.Rename, () => session.UpdateDraft( draft, "<invalid" ) );
            Check( draft is { Modified: true, Draft: "<invalid" } );
            Check( ReferenceEquals( session.Project.After, revision ) && !revision.Resources.ContainsKey( Extra ) );
            Check( revision.Resources.ContainsKey( First ) && revision.Resources.ContainsKey( Last ) );
            return;

            async Task CheckLateReplyAsync( EpubFileAction action, Action invalidate )
            {
                TaskCompletionSource<( string Name, string? Title )?> answer = new();
                var pending = view.ChangeAsync( action, () => path, _ => answer.Task );
                Check( !pending.IsCompleted );
                invalidate();
                var version = session.ChangeVersion;
                answer.SetResult( ( Extra, null ) );
                try
                {
                    await pending;
                    Check( false );
                }
                catch ( BookOperationRefusedException error )
                {
                    Check( error.Message == ErrorText.TheFilesChangedBeforeTheOperationWasApplied );
                }
                Check( session.ChangeVersion == version );
            }
        } );

        // #646 and #648. A cancelled name, the current name and a reply to a retired view are all no-ops.
        await WithRevision( "Cancellation and view disposal leave history and resources alone",
            async ( view, session ) =>
        {
            var version = session.ChangeVersion;
            Check( await view.ChangeAsync( EpubFileAction.Add, () => null, _ => Task.FromResult<( string, string? )?>( null ) ) is null );
            Check( await view.ChangeAsync( EpubFileAction.Rename, () => First, name => Task.FromResult<( string, string? )?>( ( name!, null ) ) ) is null );
            var result = await view.ChangeAsync( EpubFileAction.Add, () => null, _ =>
            {
                view.Dispose();
                return Task.FromResult<( string, string? )?>( ( Extra, "Appendix" ) );
            } );
            Check( result is null && !session.CanUndo && session.ChangeVersion == version );
            Check( !session.Project.After!.Resources.ContainsKey( Extra ) );
        } );

        // #646, #471 and #632. The insertion command also checks text editing, while find references needs a tree item.
        await WithRevision( "File and insert actions use exact bindings and localized current refusals",
            async ( view, _ ) =>
        {
            string? selected = null;
            var blocked = "read-only";
            string? found = null;
            var splits = 0;
            List<EpubFileAction> actions = [];
            EpubFileCommands commands = new( () => view, () => selected, key => "sr " + key );
            CommandRegistry<ICommandDeclaration> router = new( () => null, () => [] );
            commands.Register( router,
                action =>
            {
                actions.Add( action );
                return Task.CompletedTask;
            },
                path =>
            {
                found = path;
                return Task.CompletedTask;
            },
                () =>
            {
                splits ++;
                return Task.CompletedTask;
            },
                () => blocked );
            // #679. The explorer has its own short captions and order, with no text-only section break.
            var menu = EpubFileCommands.ExplorerMenu().ToArray();
            Check( menu.Select( entry => entry.Id ).SequenceEqual( [
                "file-add-document", "file-rename", "file-remove", "file-references", "file-move-up", "file-move-down"
            ] ) );
            Check( menu.All( entry => router.HasHandler( entry.Id ) && !string.IsNullOrWhiteSpace( entry.Title ) ) );
            foreach ( var entry in EpubFileCommands.Files.Concat( EpubFileCommands.Insert ) )
            {
                Check( router.HasHandler( entry.Id ) && !router.HasHandler( entry.Id + "-other" ) );
            }
            Check( await router.ExecuteAsync( "insert-section-break" ) == blocked && splits == 0 );
            Check( await router.ExecuteAsync( "file-references" ) == "sr SelectARevisionFileInBook" && found is null );
            Check( await router.ExecuteAsync( "file-add-document" ) is null );
            selected = Last;
            blocked = null;
            Check( await router.ExecuteAsync( "file-references" ) is null && found == Last );
            Check( await router.ExecuteAsync( "insert-section-break" ) is null && splits == 1 );
            foreach ( var id in new[] { "file-rename", "file-remove", "file-move-up", "file-move-down" } )
            {
                Check( await router.ExecuteAsync( id ) is null );
            }
            Check( actions is [ EpubFileAction.Add, EpubFileAction.Rename, EpubFileAction.Remove, EpubFileAction.MoveUp, EpubFileAction.MoveDown ] );
            view.Dispose();
            Check( await router.ExecuteAsync( "file-add-document" ) == "sr OpenAnEPUBRevisionToChangeItsFiles" );
        } );
        return Complete();

        Task WithRevision( string name, Func<EpubStructureSession, EditingSession, Task> verify ) => Test( name,
            async () =>
        {
            EditingSession session = new();
            session.SetBook( BookSide.Revision, await TwoChapters() );
            using var scope = new SessionScope<EditingSession>( factory, session );
            await verify( scope.Find<EpubStructureSession>()!, session );
        } );

        static Task<Book> TwoChapters() => ChapterBook( ( First, "<p>A</p>" ), ( Last, "<p>B</p>" ) );
    }
}
