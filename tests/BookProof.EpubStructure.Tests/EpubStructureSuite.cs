using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.Core;
using Vipl.BookProof.EpubNavigation.Localization;
using Vipl.BookProof.Modules;
using Vipl.BookProof.TestFixtures;
using Xunit;

namespace Vipl.BookProof.EpubStructure.Tests;

public sealed partial class EpubStructureSuite : BookFixtureSuite
{
    private const string First = "first.xhtml";
    private const string Last = "last.xhtml";
    private const string Extra = "appendix.xhtml";
    // #646, #471 and #632. Contents and the page list follow the navigation document. The structure (#463) has a rule of its own
    // instead, so a book without a navigation document can still show it. The rule was that of the package while a dialog showed only
    // the applied package. The pane that replaces it shows the drafts too ("draft preservation"), so it needs only a revision.
    [ Fact( DisplayName = "Contents commands follow the navigation document and the structure follows a rule of its own" ) ]
    public async Task RoutesNavigationCommands()
    {
        var navigation = "no navigation document";
        string? structure = null;
        string? action = null;
        ContentsCommands commands = new( () => navigation, () => structure );
        CommandRegistry<ICommandDeclaration> router = new( () => null, () => [] );
        string[] contents = [ "toc", "generate-toc", "page-list" ];
        commands.Register( router, new( Record( contents[ 0 ] ), Record( contents[ 1 ] ), Record( contents[ 2 ] ), Record( ContentsCommands.Overview ) ) );
        Assert.True( contents.All( id => router.Unavailable( id ) == navigation ) );
        Assert.True( await router.ExecuteAsync( "toc" ) == navigation && action is null );
        Assert.True( await router.ExecuteAsync( "structure-overview" ) is null && action == "structure-overview" );
        structure = "no revision";
        navigation = null;
        Assert.True( router.Unavailable( "structure-overview" ) == structure );
        foreach ( var id in contents )
        {
            Assert.True( await router.ExecuteAsync( id ) is null && action == id );
        }

        return;
        Func<Task> Record( string id ) => () =>
        {
            action = id;
            return Task.CompletedTask;
        };
    }

    // #39 (fe7d0cf7) and #646. Editing the spine is one Core transaction per action, independent of the tree control.
    // #646, #471 and #632. EpubStructure owns the package rule that the host applied to metadata, the cover and the
    // manifest: an editable EPUB revision first, then no pending draft of its package document.
    [ Fact( DisplayName = "Package commands need an EPUB revision and refuse while its package document has a draft" ) ]
    public async Task RequiresCleanPackage()
    {
        EditingSession session = new();
        var executed = 0;
        PackageCommands commands = new( () => session, key => "sr" + key );
        CommandRegistry<ICommandDeclaration> router = new( () => null, () => [] );
        string[] ids = [ "metadata", "metadata-language", "metadata-identifier", "book-cover", "edit-manifest" ];
        List<MetadataValue> opened = [];
        commands.Register( router, new( first =>
        {
            opened.Add( first );
            return Count();
        }, Count, Count ) );
        Assert.True( ids.All( id => router.Unavailable( id ) == "srOpenAnEPUBRevisionToEditItsMetadata" ) );
        var book = await TwoChapters();
        session.SetBook( BookSide.Revision, book );
        foreach ( var id in ids )
        {
            Assert.True( await router.ExecuteAsync( id ) is null );
        }

        Assert.True( executed == ids.Length );
        // #746, "give each action one identity": the three commands for the metadata of a book open its form at different values.
        Assert.Equal( [ MetadataValue.Title, MetadataValue.Language, MetadataValue.Identifier ], opened );
        var package = session.Open( BookSide.Revision, book.PackagePath! );
        session.UpdateDraft( package, package.Draft + "\n" );
        Assert.True( ids.All( id => router.Unavailable( id ) == "srApplyOrDiscardThePackageDraftFirst" ) );
        Assert.True( await router.ExecuteAsync( "metadata" ) == commands.Unavailable() && executed == ids.Length );
        return;
        Task Count()
        {
            executed ++;
            return Task.CompletedTask;
        }
    }

    [ Fact( DisplayName = "Add follows the selected spine item and moving, renaming and removing each undo separately" ) ]
    public async Task EditsSpineWithSeparateUndo()
    {
        await WithRevision( async ( view, session ) =>
        {
            var path = First;
            var reply = Extra;
            List<string?> prompts = [];
            Assert.True( await Change( EpubFileAction.Add ) == new EpubFileChange( Extra ) );
            Assert.True( Spine() is [ First, Extra, Last ] );
            path = Extra;
            await Change( EpubFileAction.MoveUp );
            Assert.True( Spine() is [ Extra, First, Last ] );
            await Change( EpubFileAction.MoveDown );
            Assert.True( Spine() is [ First, Extra, Last ] );
            reply = "middle.xhtml";
            Assert.True( await Change( EpubFileAction.Rename ) == new EpubFileChange( reply, Extra ) );
            path = reply;
            await Change( EpubFileAction.Remove );
            Assert.Equal( [ null, Extra ], prompts );
            Assert.True( Spine() is [ First, Last ] && !session.Project.After!.Resources.ContainsKey( reply ) );
            await session.UndoAsync( ct: TestContext.Current.CancellationToken );
            Assert.True( Spine() is [ First, "middle.xhtml", Last ] );
            await session.UndoAsync( ct: TestContext.Current.CancellationToken );
            Assert.True( Spine() is [ First, Extra, Last ] );
            return;
            string[] Spine() => [ .. session.Project.After!.Documents.Select( document => document.Path ) ];
            Task<EpubFileChange?> Change( EpubFileAction action ) => view.ChangeAsync( action,
                () => path,
                name =>
            {
                prompts.Add( name );
                return Task.FromResult<( string, string? )?>( ( reply, "Appendix" ) );
            } );
        } );
    }

    // #39 and #648. A same-path replacement, moving the selection or changing a draft invalidates a naming request.
    [ Fact( DisplayName = "A delayed name cannot edit a different revision, selection or draft" ) ]
    public async Task RejectsStaleNames()
    {
        await WithRevision( async ( view, session ) =>
        {
            var path = First;
            var revision = await TwoChapters();
            await CheckLateReplyAsync( EpubFileAction.Add, () => session.SetBook( BookSide.Revision, revision ) );
            await CheckLateReplyAsync( EpubFileAction.Rename, () => path = Last );
            var draft = session.Open( BookSide.Revision, Last );
            await CheckLateReplyAsync( EpubFileAction.Rename, () => session.UpdateDraft( draft, "<invalid" ) );
            Assert.True( draft is { Modified: true, Draft: "<invalid" } );
            Assert.True( ReferenceEquals( session.Project.After, revision ) && !revision.Resources.ContainsKey( Extra ) );
            Assert.True( revision.Resources.ContainsKey( First ) && revision.Resources.ContainsKey( Last ) );
            return;
            async Task CheckLateReplyAsync( EpubFileAction action, Action invalidate )
            {
                TaskCompletionSource<( string Name, string? Title )?> answer = new();
                var pending = view.ChangeAsync( action, () => path, _ => answer.Task );
                Assert.False( pending.IsCompleted );
                invalidate();
                var version = session.ChangeVersion;
                answer.SetResult( ( Extra, null ) );
                try
                {
                    await pending;
                    Assert.Fail();
                }
                catch ( BookOperationRefusedException error )
                {
                    Assert.True( error.Message == EpubNavigationErrors.TheFilesChangedBeforeTheOperationWasApplied );
                }

                Assert.True( session.ChangeVersion == version );
            }
        } );
    }

    // #646 and #648. A cancelled name, the current name and a reply to a retired view are all no-ops.
    [ Fact( DisplayName = "Cancellation and view disposal leave history and resources alone" ) ]
    public async Task PreservesCancelledState()
    {
        await WithRevision( async ( view, session ) =>
        {
            var version = session.ChangeVersion;
            Assert.True( await view.ChangeAsync( EpubFileAction.Add, () => null, _ => Task.FromResult<( string, string? )?>( null ) ) is null );
            Assert.True( await view.ChangeAsync( EpubFileAction.Rename, () => First, name => Task.FromResult<( string, string? )?>( ( name!, null ) ) ) is null );
            var result = await view.ChangeAsync( EpubFileAction.Add, () => null, _ =>
            {
                view.Dispose();
                return Task.FromResult<( string, string? )?>( ( Extra, "Appendix" ) );
            } );
            Assert.True( result is null && !session.CanUndo && session.ChangeVersion == version );
            Assert.False( session.Project.After!.Resources.ContainsKey( Extra ) );
        } );
    }

    // #646, #471 and #632. The insertion command also checks text editing, while find references needs a tree item.
    // #463 ("Reorder/split/merge/rename/reparent"). A document is merged like the other file commands, and blocks are moved like a section break
    // is inserted. A command that names its file needs no tree item.
    [ Fact( DisplayName = "File and insert actions use exact bindings and localized current refusals" ) ]
    public async Task BindsLocalizedCommands()
    {
        await WithRevision( async ( view, _ ) =>
        {
            string? selected = null;
            var blocked = "read-only";
            string? found = null;
            var splits = 0;
            List<( EpubFileAction Action, string? File )> actions = [];
            List<int> moves = [];
            EpubFileCommands commands = new( () => view, () => selected, key => "sr " + key );
            CommandRegistry<ICommandDeclaration> router = new( () => null, () => [] );
            commands.Register( router,
                ( action, file ) =>
            {
                actions.Add( ( action, file() ) );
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
                direction =>
            {
                moves.Add( direction );
                return Task.CompletedTask;
            },
                () => blocked );
            // #679. The explorer has its own short captions and order, with no text-only section break.
            var menu = EpubFileCommands.ExplorerMenu().ToArray();
            Assert.True( menu.Select( entry => entry.Id ).SequenceEqual( [ "file-add-document", "file-rename", "file-remove", "file-references", "file-move-up", "file-move-down", "file-merge-next" ] ) );
            Assert.True( menu.All( entry => router.HasHandler( entry.Id ) && !string.IsNullOrWhiteSpace( entry.Title ) ) );
            foreach ( var entry in EpubFileCommands.Files.Concat( EpubFileCommands.Insert ) )
            {
                Assert.True( router.HasHandler( entry.Id ) && !router.HasHandler( entry.Id + "-other" ) );
            }

            Assert.True( await router.ExecuteAsync( "insert-section-break" ) == blocked && splits == 0 );
            Assert.True( await router.ExecuteAsync( "move-blocks-next" ) == blocked && moves is [] );
            Assert.True( await router.ExecuteAsync( "file-merge-next:" + First ) is null && actions is [ ( EpubFileAction.MergeNext, First ) ] );
            actions.Clear();
            Assert.True( await router.ExecuteAsync( "file-references" ) == "sr SelectARevisionFileInBook" && found is null );
            Assert.True( await router.ExecuteAsync( "file-add-document" ) is null );
            selected = Last;
            blocked = null;
            Assert.True( await router.ExecuteAsync( "file-references" ) is null && found == Last );
            Assert.True( await router.ExecuteAsync( "insert-section-break" ) is null && splits == 1 );
            foreach ( var id in new[]
            {
                "file-rename", "file-remove", "file-move-up", "file-move-down", "file-merge-next", "move-blocks-previous", "move-blocks-next"
            } )
            {
                Assert.True( await router.ExecuteAsync( id ) is null );
            }

            Assert.Equal( [ ( EpubFileAction.Add, null ),
                ( EpubFileAction.Rename, Last ),
                ( EpubFileAction.Remove, Last ),
                ( EpubFileAction.MoveUp, Last ),
                ( EpubFileAction.MoveDown, Last ),
                ( EpubFileAction.MergeNext, Last ) ],
                actions );
            Assert.Equal( [ - 1, 1 ], moves );
            view.Dispose();
            Assert.Equal( "sr OpenAnEPUBRevisionToChangeItsFiles", await router.ExecuteAsync( "file-add-document" ) );
            Assert.Equal( "sr OpenAnEPUBRevisionToChangeItsFiles", await router.ExecuteAsync( "file-rename:" + First ) );
        } );
    }

    private static async Task WithRevision( Func<EpubStructureSession, EditingSession, Task> verify )
    {
        await using var host = ModuleComposition.Build( new ServiceCollection(), [ new EpubStructureModule() ] );
        var factory = host.GetRequiredService<IServiceScopeFactory>();
        EditingSession session = new();
        session.SetBook( BookSide.Revision, await TwoChapters() );
        using var scope = new SessionScope<EditingSession>( factory, session );
        await verify( scope.Find<EpubStructureSession>()!, session );
    }

    private static Task<Book> TwoChapters() => ChapterBook( ( First, "<p>A</p>" ), ( Last, "<p>B</p>" ) );
}
