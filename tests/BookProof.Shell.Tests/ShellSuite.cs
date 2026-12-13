using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.Core;
using Vipl.BookProof.Modules;
using Vipl.BookProof.TestFixtures;

namespace Vipl.BookProof.Shell.Tests;

internal sealed class ShellSuite : BookFixtureSuite
{
    private static readonly WorkspaceDescriptor EditLayout = WorkspaceCatalog.LegacyLayout( WorkMode.Edit );
    private static readonly WorkspaceDescriptor CompareLayout = WorkspaceCatalog.LegacyLayout( WorkMode.Compare );

    internal async Task<int> RunAsync()
    {
        await using var host = ModuleComposition.Build( new ServiceCollection(), [ new ShellModule() ] );
        var factory = host.GetRequiredService<IServiceScopeFactory>();

        // #647 and #412. Prior to this extraction fdbeb901 accepted undefined tabs in both lists.
        await Test( "Composition rejects unknown tabs, invalid arrangements and duplicate or missing layouts",
            () =>
        {
            Reject( EditLayout with
            {
                Tabs = EditLayout.Tabs.Add( ( StudioRibbonTab ) 999 )
            } );
            Reject( EditLayout with
            {
                Optional = [ ( StudioRibbonTab ) 999 ]
            } );
            Reject( EditLayout with
            {
                Arrangement = ( EditingArrangement ) 999
            } );
            Reject( EditLayout with
            {
                Optional = [ StudioRibbonTab.View ]
            } );
            Reject( CompareLayout );
            Reject( null );
            return Task.CompletedTask;

            static void Reject( WorkspaceDescriptor? edit )
            {
                try
                {
                    _ = new WorkspaceRegistry( edit is null ? [ CompareLayout ] : [ CompareLayout, edit ], kind => kind.ToString() );
                }
                catch ( InvalidOperationException error ) when ( error.Message == ( edit?.Kind ?? WorkspaceKind.Edit ).ToString() )
                {
                    return;
                }
                Check( false );
            }
        } );

        // #646, #647 and #471. The picker filters installed workspaces while the router retains all twelve stable IDs.
        await Test( "A minimal edition retains the stored workspace and responds only to exact commands",
            async () =>
        {
            WorkspaceRegistry layouts = new( [ CompareLayout, EditLayout ], kind => kind.ToString() );
            Check( layouts.Choices.Select( entry => entry.Kind ).SequenceEqual( [ WorkspaceKind.Edit, WorkspaceKind.Compare ] ) );
            WorkspaceState state = new()
            {
                Workspace = WorkspaceKind.Print,
                Mode = WorkMode.Edit
            };
            Check( layouts.Current( state ) == EditLayout && state.Workspace == WorkspaceKind.Print );
            var session = new EditingSession();
            using var scope = new SessionScope<EditingSession>( factory, session );
            var view = scope.Find<ShellSession>()!;
            CommandRegistry<ICommandDeclaration> router = new( () => null, () => [] );
            List<WorkspaceKind> opened = [];
            WorkspaceRegistry.Register( router,
                kind =>
            {
                opened.Add( kind );
                return Task.CompletedTask;
            },
                kind => layouts.Contains( kind ) ? view.Unavailable( kind, key => "sr " + key ) : "sr WorkspaceNotIncluded" );
            Check( WorkspaceRegistry.Definitions.Select( item => item.Kind ).SequenceEqual( Enum.GetValues<WorkspaceKind>() ) );
            foreach ( var ( kind, id, _ ) in WorkspaceRegistry.Definitions )
            {
                Check( id == "workspace-" + kind.ToString().ToLowerInvariant() && router.HasHandler( id ) );
            }
            Check( !router.HasHandler( "workspace-unknown" ) );
            Check( await router.ExecuteAsync( "workspace-compare" ) == "sr OpenABookSourceBeforeUsingOrSavingA" );
            session.SetBook( BookSide.Original, await BookAsync() );
            Check( await router.ExecuteAsync( "workspace-edit" ) == "sr OpenARevisionEPUBFirst" );
            Check( await router.ExecuteAsync( "workspace-compare" ) is null );
            session.SetBook( BookSide.Revision, await BookAsync() );
            Check( await router.ExecuteAsync( "workspace-print" ) == "sr WorkspaceNotIncluded" );
            Check( await router.ExecuteAsync( "workspace-edit" ) is null && opened is [ WorkspaceKind.Compare, WorkspaceKind.Edit ] );
        } );

        // #648 and #647. Selecting the missing Original during Compare is valid. A replaced revision or disposed view is not.
        await Test( "Only the initiating view can store its surface after choosing a comparison source",
            async () =>
        {
            var session = new EditingSession();
            session.SetBook( BookSide.Revision, await BookAsync() );
            var state = session.Workspace;
            state.Mode = WorkMode.Edit;
            state.Workspace = WorkspaceKind.Edit;
            WorkspaceSurfaceState comparison = new()
            {
                RibbonTab = StudioRibbonTab.Compare,
                Layout = WorkspaceLayoutKind.Compare
            };
            state.Surfaces[ WorkspaceKind.Compare ] = comparison;
            using var first = new SessionScope<EditingSession>( factory, session );
            using var second = new SessionScope<EditingSession>( factory, session );
            var expired = first.Find<ShellSession>()!.Prepare( CompareLayout )!;
            var view = second.Find<ShellSession>()!;
            var old = view.Prepare( CompareLayout )!;
            first.Dispose();
            Check( !expired.TryEnter( WorkspaceKind.Edit, new(), out _ ) && old.IsCurrent );
            session.SetBook( BookSide.Revision, await BookAsync() );
            Check( !old.TryEnter( WorkspaceKind.Edit, new(), out _ ) && !state.Surfaces.ContainsKey( WorkspaceKind.Edit ) );
            var superseded = view.Prepare( CompareLayout )!;
            state.Workspace = WorkspaceKind.Print;
            second.OnChanged();
            Check( !superseded.TryEnter( WorkspaceKind.Edit, new(), out _ ) && state.ActiveWorkspace == WorkspaceKind.Print );
            state.Workspace = WorkspaceKind.Edit;
            Check( !superseded.IsCurrent );
            var earlier = view.Prepare( CompareLayout )!;
            var change = view.Prepare( CompareLayout )!;
            Check( !earlier.TryEnter( WorkspaceKind.Edit, new(), out _ ) );
            session.SetBook( BookSide.Original, await BookAsync() );
            second.OnChanged();
            WorkspaceSurfaceState outgoing = new()
            {
                RibbonTab = StudioRibbonTab.Insert
            };
            var version = session.ChangeVersion;
            Check( change.TryEnter( WorkspaceKind.Edit, outgoing, out var saved ) && ReferenceEquals( comparison, saved ) );
            Check( state.ActiveWorkspace == WorkspaceKind.Compare && change.IsCurrent );
            Check( !change.TryEnter( WorkspaceKind.Edit, new(), out _ ) && ReferenceEquals( outgoing, state.Surfaces[ WorkspaceKind.Edit ] ) );
            Check( session.ChangeVersion == version && !session.CanUndo );
            second.Dispose();
            Check( !change.IsCurrent && view.Prepare( EditLayout ) is null );
        } );
        return Complete();
    }

    private static Task<Book> BookAsync() => ChapterBook( ( "first.xhtml", "<p>Text</p>" ) );
}
