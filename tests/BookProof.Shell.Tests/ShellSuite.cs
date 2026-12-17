using System.Collections.Immutable;
using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.Core;
using Vipl.BookProof.Modules;
using Vipl.BookProof.Ribbon;
using Vipl.BookProof.Shell.Dialogs;
using Vipl.BookProof.Shell.Docking;
using Vipl.BookProof.Shell.Localization;
using Vipl.BookProof.Shell.Preferences;
using Vipl.BookProof.Shell.Routing;
using Vipl.BookProof.Shell.Status;
using Vipl.BookProof.Shell.Themes;
using Vipl.BookProof.TestFixtures;
using Vipl.BookProof.UI.Dialogs;

namespace Vipl.BookProof.Shell.Tests;

internal sealed partial class ShellSuite : BookFixtureSuite
{
    private static readonly WorkspaceDescriptor EditLayout = WorkspaceCatalog.LegacyLayout( WorkMode.Edit );
    private static readonly WorkspaceDescriptor CompareLayout = WorkspaceCatalog.LegacyLayout( WorkMode.Compare );

    internal async Task<int> RunAsync()
    {
        // #647 and #652. A custom menu can outlive a feature. Only installed commands appear, in placement order.
        await Test( "Context menus retain unavailable definitions but omit absent commands",
            () =>
        {
            CommandDefinition[] definitions = [ new( "save", "Save", "File" ), new( "open", "Open", "File", MissingHandlerReason: "offline" ) ];
            var catalog = definitions.ToDictionary( definition => definition.Id, StringComparer.Ordinal );
            ContextCommandGroup files = new( null, null, "open", "print", "save" );
            Check( files.Installed( catalog ).SequenceEqual( definitions.Reverse() ) );
            Check( new ContextCommandGroup( "Print", null, "print" ).Installed( catalog ).Length == 0 );
            return Task.CompletedTask;
        } );

        // #646 and #652. F5 belongs to the explorer alone. An absent file module leaves no empty group.
        await Test( "Explorer shortcuts and file actions follow the installed catalog",
            () =>
        {
            CommandDefinition[] definitions = [ new( "refresh-outline", "Refresh", "Book", new( Key.F5, Scope: ShortcutScope.Explorer ) ) ];
            CommandRouter router = new( () => null, () => definitions );
            KeyEventArgs refresh = new()
            {
                Key = Key.F5
            };
            Check( router.Shortcut( refresh ) is null && router.Shortcut( refresh, true ) is null );
            Check( router.ExplorerShortcut( refresh ) == "refresh-outline" );
            Check( router.ExplorerShortcut( new()
            {
                Key = Key.F5,
                KeyModifiers = KeyModifiers.Alt
            } ) is null );
            List<string> tracked = [];
            var menu = ContextMenuCommands.Explorer( definitions, [ ( "file-rename", "Rename" ) ], ( id, _ ) => tracked.Add( id ) );
            Check( tracked is [ "refresh-outline" ] && menu.Items.Single() is MenuItem { InputGesture.Key: Key.F5 } );
            return Task.CompletedTask;
        } );

        // #646 and #681. A refused write reveals its finding only after the document and file gates reopen.
        await Test( "Workspace dispatch waits for file writes and reveals a blocked export without running it",
            async () =>
        {
            CommandRouter router = new( () => null, () => [] );
            InputGate inputs = new();
            FileWriteState writes = new();
            List<string> revealed = [];
            router.Register( ProjectFileCommands.Export, () => Task.FromException( new InvalidOperationException() ), () => "invalid" );
            Button export = new();
            using ( inputs.Lock( export ) )
            {
                Check( await Export() == ShellText.WaitForTheDocumentChangeToFinish );
                // #651, build 1805. Force a continuation before the lease restores the control.
                await writes.Begin( FileWrite.Project, async () => await Task.Yield() );
                Check( !export.IsEnabled );
                Check( await Export() == ShellText.AFileWriteIsInProgressNewEditsRemain );
                writes.End();
            }
            Check( export.IsEnabled );
            Check( revealed.Count == 0 );
            Check( await Export() is null && revealed is [ "invalid" ] );
            return;

            Task<string?> Export() => router.DispatchAsync( ProjectFileCommands.Export, writes, inputs, () => "problem", reason =>
            {
                revealed.Add( reason );
                return Task.CompletedTask;
            } );
        } );

        // #646 and #651. The initial catalog and controls created for a live view use the same dispatch path.
        await Test( "Menu, ribbon and later buttons dispatch their own placed IDs once",
            () =>
        {
            List<string> dispatched = [];
            Button ribbon = new();
            MenuItem menu = new();
            Button later = new();
            Dictionary<string, List<Control>> controls = new()
            {
                [ "read" ] = [ ribbon, menu ]
            };
            CommandPlacements placements = new( new( () => null, () => [] ), controls, ( _, _, _ ) => throw new InvalidOperationException() );
            placements.Attach( dispatched.Add );
            CommandPlacements.Attach( "bookmark", later, dispatched.Add );
            ribbon.RaiseEvent( new( Button.ClickEvent ) );
            menu.RaiseEvent( new( MenuItem.ClickEvent ) );
            later.RaiseEvent( new( Button.ClickEvent ) );
            Check( dispatched is [ "read", "read", "bookmark" ] );
            return Task.CompletedTask;
        } );

        // #646 and TD-82 (#635). A command can appear on multiple pages and in a menu. Re-evaluate
        // its predicate once and honor the controls installed at refresh time, including late placements.
        await Test( "One availability read updates every current placement and skips unplaced commands",
            () =>
        {
            var reads = 0;
            var reason = "busy";
            CommandRouter router = new( () => null, () => [] );
            router.Register( "placed", () =>
            {
            }, () =>
            {
                reads ++;
                return reason;
            } );
            router.Register( "unplaced", () =>
            {
            }, () => throw new InvalidOperationException() );
            Dictionary<string, List<Control>> controls = new( StringComparer.Ordinal )
            {
                [ "placed" ] = [ new Button(), new Button() ]
            };
            CommandPlacements placements = new( router, controls, ( _, _, _ ) => throw new InvalidOperationException() );
            placements.Refresh( [ "unplaced", "placed" ], _ => "help" );
            Check( reads == 1 && controls[ "placed" ].All( c => !c.IsEnabled && Equals( ToolTip.GetTip( c ), "busy" ) ) );
            var removed = controls[ "placed" ][ 0 ];
            controls[ "placed" ][ 0 ] = new Button();
            reason = null;
            placements.Refresh( [ "placed" ], _ => "help" );
            Check( reads == 2 && !removed.IsEnabled && controls[ "placed" ].All( c => c.IsEnabled && Equals( ToolTip.GetTip( c ), "help" ) ) );
            return Task.CompletedTask;
        } );

        await NamedLayoutChecks();
        await Recovery();
        await ProjectSaving();
        await ProjectOpening();
        await ProjectClosing();

        // #573 and #651: both single-view orientations use the smaller dimension for touch at the 600 dp boundary.
        await Test( "Workspace form factors use the touch breakpoint and preserve wide desktop layouts",
            () =>
        {
            Check( WorkspaceFormFactors.Classify( new( 600, 900 ), true ) == WorkspaceFormFactor.Tablet );
            Check( WorkspaceFormFactors.Classify( new( 900, 599 ), true ) == WorkspaceFormFactor.Phone );
            Check( WorkspaceFormFactors.Classify( new( 599, 900 ), false ) == WorkspaceFormFactor.Phone );
            Check( WorkspaceFormFactors.Classify( new( 900, 599 ), false ) == WorkspaceFormFactor.Desktop );
            return Task.CompletedTask;
        } );

        // #646 and #651: shortcuts and palette results resolve against this window's contributed catalog, including replacements.
        await Test( "A shell router resolves workspace and source bindings against its current catalog",
            () =>
        {
            CommandDefinition[] catalog =
            [
                new( "workspace-action", "Workspace", "Commands", new( Key.F6 ) ),
                new( "source-action", "Source", "Commands", new( Key.F6, Scope: ShortcutScope.Source ) )
            ];
            var router = new CommandRouter( () => null, () => catalog );
            var press = new KeyEventArgs
            {
                Key = Key.F6
            };
            Check( router.Shortcut( press ) == "workspace-action" && router.Shortcut( press, true ) == "source-action" );
            catalog = [ catalog[ 1 ] ];
            Check( router.Shortcut( press ) is null && router.Shortcut( press, true ) == "source-action" );
            Check( router.Search( "", [] ) is [ { Id: "source-action" } ] );
            return Task.CompletedTask;
        } );
        await using var provider = ModuleComposition.Build( new ServiceCollection(), [ new ShellModule() ] );
        var factory = provider.GetRequiredService<IServiceScopeFactory>();

        // #648 and #651. A replacement session may reuse both the path and the draft version in the open dialog.
        await Test( "History refuses a pending choice after the window changes session",
            async () =>
        {
            var session = new EditingSession();
            CommandRegistry<ICommandDeclaration> router = new( () => null, () => [] );
            TaskCompletionSource<HistoryDirection?> answer = new();
            string? status = null;
            var history = new HistoryCommand( () => session, () => null, _ => answer.Task,
                _ => throw new InvalidOperationException(), message => status = message );
            history.Register( router );
            Check( router.Unavailable( "history" ) is not null );
            var book = await ChapterBook( ( "page.xhtml", "<p>Original</p>" ) );
            session.SetBook( BookSide.Revision, book );
            var pending = router.ExecuteAsync( "history" );
            Check( !pending.IsCompleted );
            session = new();
            session.SetBook( BookSide.Revision, book );
            answer.SetResult( HistoryDirection.Undo );
            Check( await pending is null && status == ShellText.HistoryContextChanged );
        } );

        // #647 and #651. The same panel must follow a replacement session without rebuilding the window.
        await Test( "History panel commands and draft rows follow the current session",
            async () =>
        {
            var definition = provider.GetServices<PanelDefinition>().OfType<PanelDefinition<PanelHost<INameScope, Button>, Control>>().Single( panel => panel.Id == "history" );
            var session = new EditingSession();
            List<string> commands = [];
            var view = definition.Create( new( new NameScope(),
                ( id, _, _ ) =>
                {
                    commands.Add( id );
                    return new Button();
                },
                () => session, () => null ) );
            var panel = ( StackPanel ) view.Content;
            var rows = panel.Children.OfType<ListBox>().Single();
            view.Refresh( session.Workspace );
            Check( commands.SequenceEqual( [ "undo", "redo", "history" ] ) && rows.Items.Count == 0 );

            session = new();
            session.SetBook( BookSide.Revision, await ChapterBook( ( "page.xhtml", "<p>First</p>" ) ) );
            session.Open( BookSide.Revision, "page.xhtml" );
            view.Refresh( session.Workspace );
            var snapshot = session.CaptureHistory( null );
            Check( panel.Children.OfType<TextBlock>().Single().Text == HistoryPresentation.Summary( snapshot ) );
            Check( rows.Items.Count == 1 && rows.Items.OfType<string>().SequenceEqual( HistoryPresentation.DraftRows( snapshot ) ) );
        } );

        // #648 and #634. A save keeps the edit version. Each window decides independently which deliveries still matter.
        await Test( "A saved session drops queued edits and a retired window receives no further changes",
            () =>
        {
            var session = new EditingSession();
            var queued = new Queue<Action>();
            var seen = new List<SessionChangeKind>();
            var live = true;
            using var first = new SessionObservation( session, Open, queued.Enqueue, _ => live, change => seen.Add( change.Kind ) );
            using var second = new SessionObservation( session, Open, queued.Enqueue, _ => true, _ => throw new InvalidOperationException() );
            Check( !ReferenceEquals( first.Participants.Find<ShellSession>(), second.Participants.Find<ShellSession>() ) );
            session.Touch();
            session.MarkSaved();
            second.Dispose();
            Check( second.Participants.Find<ShellSession>() is null );
            while ( queued.TryDequeue( out var deliver ) )
            {
                deliver();
            }
            Check( seen.SequenceEqual( [ SessionChangeKind.Saved ] ) );
            session.Touch();
            live = false;
            queued.Dequeue()();
            Check( queued.Count == 0 && seen.Count == 1 );
            return Task.CompletedTask;

            SessionScope<EditingSession> Open( EditingSession current ) => new( factory, current );
        } );

        // #651: a pending import belongs to this workspace. A close during either await leaves the kept list alone.
        await Test( "Closing during portable workspace import cannot overwrite the kept definition",
            async () =>
            {
                var state = new WorkspaceState
                {
                    Mode = WorkMode.Edit
                };
                var saved = WorkspaceLibrary.Capture( EditLayout, state, null, StudioRibbonTab.Home, "Desk", WorkspaceLayouts.Default( WorkspaceLayoutKind.Edit ) );
                ImmutableArray<byte> bytes = [ .. Encoding.UTF8.GetBytes( CustomWorkspaceFile.Serialize( saved ) ) ];
                var closed = false;
                var writes = 0;
                var choices = 0;
                var library = new WorkspaceLibrary( () => [ saved ],
                    _ =>
                    {
                        writes ++;
                        return true;
                    }, _ => true, () => closed );
                await library.ImportAsync( "desk.bpworkspace",
                    _ =>
                    {
                        closed = true;
                        return Task.FromResult( bytes );
                    }, Resolve );
                Check( writes == 0 && choices == 0 );
                closed = false;
                await library.ImportAsync( "desk.bpworkspace", _ => Task.FromResult( bytes ), Resolve );
                Check( writes == 0 && choices == 1 );
                return;

                Task<ConfirmationChoice> Resolve( string name )
                {
                    Check( name == saved.Name );
                    choices ++;
                    closed = true;
                    return Task.FromResult( ConfirmationChoice.Replace );
                }
            } );

        // #651 and #573. A phone keeps the selected visible tool and falls back in navigator, inspector, bottom order.
        await Test( "A compact workspace shows one available tool region without changing the saved layout",
            () =>
        {
            Check( WorkspacePanelLayout.SinglePanel( false, false, true, DockRegion.Right ) == ( true, false, true ) );
            Check( WorkspacePanelLayout.SinglePanel( false, false, true, DockRegion.Bottom ) == ( true, true, false ) );
            Check( WorkspacePanelLayout.SinglePanel( false, false, false, DockRegion.Bottom ) == ( false, true, true ) );
            Check( WorkspacePanelLayout.SinglePanel( true, false, true, DockRegion.Left ) == ( true, false, true ) );
            Check( WorkspacePanelLayout.SinglePanel( true, true, true, null ) == ( true, true, false ) );
            return Task.CompletedTask;
        } );

        // #651 moves the tab-strip, hidden-region and insertion checks from GuiSuite.Docking (850b1229)
        // unchanged to the package that now chooses the destination. The desktop suite still exercises real drags.
        await Test( "Dock drops choose the tab strip under the pointer or the nearest workspace edge and insert before the next header center",
            () =>
        {
            var size = new Size( 1000, 800 );
            ( DockRegion, Rect )[] strips = [ ( DockRegion.Left, new Rect( 0, 0, 200, 600 ) ), ( DockRegion.Right, new Rect( 800, 0, 200, 600 ) ) ];
            Check( DockDropTargets.RegionAt( new Point( 100, 100 ), size, strips ) == DockRegion.Left && DockDropTargets.RegionAt( new Point( 900, 100 ), size, strips ) == DockRegion.Right );
            Check( DockDropTargets.RegionAt( new Point( 500, 700 ), size, strips ) == DockRegion.Bottom );
            Check( DockDropTargets.RegionAt( new Point( 150, 500 ), size, [] ) == DockRegion.Left && DockDropTargets.RegionAt( new Point( 750, 100 ), size, [] ) == DockRegion.Right );
            Check( DockDropTargets.RegionAt( new Point( 500, 100 ), size, [] ) == DockRegion.Bottom );
            Rect?[] headers = [ new Rect( 0, 0, 100, 20 ), null, new Rect( 200, 0, 100, 20 ) ];
            Check( DockDropTargets.InsertionIndex( 10, headers ) == 0 && DockDropTargets.InsertionIndex( 60, headers ) == 2 && DockDropTargets.InsertionIndex( 260, headers ) == 3 );
            return Task.CompletedTask;
        } );

        // #651: closing a superseded report must leave the current status and its cancellation action intact.
        await Test( "Cancel only the current status operation",
            () =>
        {
            WorkProgress progress = new();
            var cancelled = 0;
            var prior = progress.Begin( WorkKind.Searching, "Old", () => cancelled -- );
            using var current = progress.Begin( WorkKind.Searching, "Current", () => cancelled ++ );
            prior.Dispose();
            Check( progress.Running is [ { Label: "Current" } ] );
            Check( progress.Cancel( WorkKind.Searching ) && !progress.Cancel( WorkKind.Searching ) );
            Check( cancelled == 1 && !progress.IsRunning( WorkKind.Searching ) );
            return Task.CompletedTask;
        } );

        // #647 and #432. Installed templates have stable IDs independent of the user's saved definitions.
        await Test( "Workspace templates require a unique ID and an installed base",
            () =>
        {
            CustomWorkspace desk = new( "desk", "Desk", WorkspaceKind.Edit, [ StudioRibbonTab.Home ], [],
                nameof( StudioRibbonTab.Home ), [], EditingArrangement.Editing, WorkspaceLayoutKind.Edit, null );
            Check( WorkspaceLibrary.Templates( [ desk ], _ => false ).IsEmpty );
            var other = desk with
            {
                Id = "alternate"
            };
            Check( WorkspaceLibrary.Templates( [ desk, other ], _ => true ) is [ { Id: "alternate" }, { Id: "desk" } ] );
            try
            {
                _ = WorkspaceLibrary.Templates( [ desk, desk ], _ => true );
                Check( false, "Duplicate workspace template was accepted" );
            }
            catch ( InvalidDataException error )
            {
                Check( error.Message.Contains( desk.Id, StringComparison.Ordinal ) );
            }
            return Task.CompletedTask;
        } );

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

        // #671: a declared start layout must exist. The default Full checks above still require Edit and Compare.
        await Test( "An edition cannot start in an omitted workspace",
            () =>
        {
            try
            {
                _ = new WorkspaceRegistry( [ EditLayout, CompareLayout ], kind => kind.ToString(), WorkspaceKind.Reading );
            }
            catch ( InvalidOperationException error ) when ( error.Message == nameof( WorkspaceKind.Reading ) )
            {
                return Task.CompletedTask;
            }
            throw new CheckFailedException( nameof( WorkspaceKind.Reading ) );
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
        // #651. Every window uses the same preferences while a project can change during a dialog.
        await Test( "An older layout dialog cannot save another project or undo a second window's save",
            async () =>
        {
            var folder = Directory.CreateTempSubdirectory();
            try
            {
                NamedLayoutStore store = new( Path.Combine( folder.FullName, "layouts.json" ) );
                InputHost host = new();
                LayoutLibrary library = new( store, () => host.Session, key => key );
                TaskCompletionSource<string?> name = new( TaskCreationOptions.RunContinuationsAsynchronously );
                var saving = library.SaveAsAsync( _ => name.Task, () => throw new InvalidOperationException() );
                host.Session = new();
                name.SetResult( "Old project" );
                Check( await saving is null && library.Read().IsEmpty );

                TaskCompletionSource<ImmutableArray<NamedWorkspaceLayout>?> changes = new( TaskCreationOptions.RunContinuationsAsynchronously );
                var editing = library.ManageAsync( _ => changes.Task );
                Check( await library.SaveAsAsync( _ => Task.FromResult<string?>( "Second window" ), () => new() ) is not null );
                changes.SetResult( [] );
                Check( await editing == ShellText.LayoutCouldNotBeStored );
                Check( library.Read() is [ { Name: "Second window" } ] );
            }
            finally
            {
                folder.Delete( true );
            }
        } );
        // #651. A layout can finish after its window has already opened a different project.
        await Test( "A named layout cannot replace the status or slots of a later session",
            async () =>
        {
            InputHost host = new();
            host.Session.SetBook( BookSide.Revision, await BookAsync() );
            TaskCompletionSource pending = new( TaskCreationOptions.RunContinuationsAsynchronously );
            LayoutController layouts = new( () => host.Session,
                () =>
{
},
                () => new(),
                ( _, _ ) => pending.Task,
                kind => kind.ToString(),
                key => key );
            var loading = layouts.ApplyNamedAsync( new()
            {
                Name = "reader",
                Kind = WorkspaceLayoutKind.Edit
            } );
            Check( !loading.IsCompleted );
            host.Session = new();
            pending.SetResult();
            Check( await loading is null && host.Session.Workspace.LayoutPresets.Count == 0 );
        } );
        // #646 and #357. Saving and resetting are separate operations, even in a revision-only session.
        await Test( "A saved preset survives reset and mode shortcuts restore the complete source arrangement",
            async () =>
        {
            EditingSession session = new();
            using var scope = new SessionScope<EditingSession>( factory, session );
            LayoutCommands commands = new( scope.Find<ShellSession>, key => key );
            List<string> applied = [];
            CommandRegistry<ICommandDeclaration> router = new( () => null, () => [] );
            commands.Register( router, Arrange, () => Task.FromResult( true ), Enter );
            Check( await router.ExecuteAsync( "mode-edit" ) == "OpenARevisionEPUBFirst" );
            Check( await router.ExecuteAsync( "layout-edit" ) == "OpenARevisionEPUBForTheEditLayout" );
            Check( await router.ExecuteAsync( "layout-compare" ) == "OpenABookSourceBeforeUsingOrSavingA" );
            Check( await router.ExecuteAsync( "layout-save" ) == "OpenABookSourceBeforeUsingOrSavingA" );
            Check( applied.Count == 0 && !router.HasHandler( "layout-edit-other" ) );
            session.SetBook( BookSide.Revision, await BookAsync() );
            Check( await router.ExecuteAsync( "layout-pdf" ) == "OpenOriginalRevisionAndPDFSourcesForThePDF" );
            foreach ( var id in new[] { "layout-edit", "layout-compare", "layout-save", "layout-reset" } )
            {
                Check( await router.ExecuteAsync( id ) is null && applied.Last() == id );
            }
            var state = session.Workspace;
            var version = session.ChangeVersion;
            var preset = WorkspaceLayouts.Default( WorkspaceLayoutKind.Edit );
            preset.NavigatorPinned = !preset.NavigatorPinned;
            LayoutCommands.Store( session, WorkspaceLayoutKind.Edit, preset );
            var reset = LayoutCommands.Select( state, WorkspaceLayoutKind.Edit, true );
            var saved = LayoutCommands.Select( state, WorkspaceLayoutKind.Edit, false );
            Check( !reset.Saved && saved.Saved && saved.Preset.NavigatorPinned != reset.Preset.NavigatorPinned );
            Check( session.ChangeVersion == version + 1 && ReferenceEquals( state.LayoutPresets[ WorkspaceLayoutKind.Edit ], preset ) );
            state.OriginalReferenceHidden = true;
            Check( await router.ExecuteAsync( "three-way" ) is null && state is { ThreeWay: true, OriginalReferenceHidden: false } );
            state.OriginalReferenceHidden = true;
            Check( await router.ExecuteAsync( "two-way" ) is null && state is { ThreeWay: false, OriginalReferenceHidden: false } );
            Check( state.Mode == WorkMode.Compare && await router.ExecuteAsync( "mode-edit" ) is null && state.Mode == WorkMode.Edit );
            return;

            Task Arrange( string id )
            {
                applied.Add( id );
                return Task.CompletedTask;
            }

            Task Enter( WorkMode mode )
            {
                session.Workspace.Mode = mode;
                return Task.CompletedTask;
            }
        } );

        // #646 and #648. A picker for a retired project must not change the next project's mode or publish a cancellation.
        await Test( "Starting comparison ignores a replacement revision or view but accepts the requested original",
            async () =>
        {
            EditingSession session = new();
            session.SetBook( BookSide.Revision, await BookAsync() );
            using var first = new SessionScope<EditingSession>( factory, session );
            using var second = new SessionScope<EditingSession>( factory, session );
            var view = first.Find<ShellSession>()!;
            LayoutCommands commands = new( () => view, key => key );
            CommandRegistry<ICommandDeclaration> router = new( () => null, () => [] );
            List<WorkMode> entered = [];
            var cancelled = 0;
            TaskCompletionSource choice = new( TaskCreationOptions.RunContinuationsAsynchronously );
            commands.Register( router,
                _ => throw new InvalidOperationException(),
                () => view.ComparisonReadyAsync( () => choice.Task, () => cancelled ++ ),
                mode =>
            {
                entered.Add( mode );
                return Task.CompletedTask;
            } );

            var pending = router.ExecuteAsync( "mode-compare" );
            Check( !pending.IsCompleted );
            session.SetBook( BookSide.Revision, await BookAsync() );
            choice.SetResult();
            Check( await pending is null && entered.Count == 0 && cancelled == 0 );
            Check( await router.ExecuteAsync( "mode-compare" ) is null && cancelled == 1 );
            choice = new( TaskCreationOptions.RunContinuationsAsynchronously );
            pending = router.ExecuteAsync( "mode-compare" );
            view = second.Find<ShellSession>()!;
            first.Dispose();
            choice.SetResult();
            Check( await pending is null && entered.Count == 0 && cancelled == 1 );
            choice = new( TaskCreationOptions.RunContinuationsAsynchronously );
            pending = router.ExecuteAsync( "mode-compare" );
            session.SetBook( BookSide.Original, await BookAsync() );
            choice.SetResult();
            Check( await pending is null && entered.SequenceEqual( [ WorkMode.Compare ] ) );
            Check( await view.ComparisonReadyAsync( () => throw new InvalidOperationException(), () => cancelled ++ ) );
            Check( cancelled == 1 );
        } );
        // #646 and #651. A pane omitted from the edition has neither a docking handler nor a palette entry.
        await Test( "All dock actions use the same installed pane and handler as the palette",
            async () =>
        {
            CommandRouter router = new( () => null, () => [] );
            List<string> actions = [];
            DockCommands.Register( router, pane => pane == "history", ( action, pane ) =>
            {
                actions.Add( action + ":" + pane );
                return Task.CompletedTask;
            }, () => null );
            var entries = DockCommands.Definitions( [ "history" ], pane => pane, "Panels" ).ToArray();
            Check( entries.Length == DockAction.All.Length && entries.All( entry => router.HasHandler( entry.Id ) ) );
            Check( !router.HasHandler( "tool:hide:issues" ) && router.HasHandler( "tool:show:book" ) );
            Check( await router.ExecuteAsync( "tool:hide:history" ) is null );
            Check( actions is [ "hide:history" ] );
        } );
        // #647 and #651. A Reading composition contributes only its own panels to the palette.
        await Test( "Panel aliases, unavailable controls and direct toggles share one pane identity",
            async () =>
        {
            var toggles = new PanelToggles( [ "history", "bookmarks", "annotations" ] );
            var aliases = toggles.Aliases( pane => pane, "View" ).Select( command => command.Id );
            Check( aliases.SequenceEqual( [ "panel-history", "panel-bookmarks", "panel-annotations" ] ) );
            // #647, #662. Saved Full aliases stay unavailable in Reading, including the dashboard.
            Check( toggles.Absent.IsSupersetOf( [ "panel-automation", "panel-publication", "panel-source", "show-notes" ] ) );
            Check( toggles.Absent.Contains( "panel-issues" ) && toggles.Absent.Contains( "layout-proofreading" ) );
            Check( toggles.Absent.Contains( "toggle-panel:issues" ) && !toggles.Absent.Contains( "toggle-panel:history" ) );
            CommandRouter router = new( () => null, () => [] );
            List<string> selected = [];
            PanelToggles.Register( router, pane =>
            {
                selected.Add( pane );
                return Task.CompletedTask;
            }, pane => pane == "issues" ? "absent" : null );
            Check( await router.ExecuteAsync( "panel-history" ) is null );
            Check( await router.ExecuteAsync( "toggle-panel:history" ) is null );
            Check( await router.ExecuteAsync( "panel-issues" ) == "absent" );
            Check( selected is [ "history", "history" ] );
        } );
        // #647 and #632. Only IDs supplied by installed modules receive exact toggle and docking commands.
        await Test( "A contributed pane can be shown and docked without an open command prefix",
            async () =>
        {
            CommandRouter router = new( () => null, () => [] );
            const string pane = "module-glossary";
            string? selected = null;
            PanelToggles.Register( router, Select, _ => null, [ pane ] );
            DockCommands.Register( router, [ pane ], ( action, id ) => Select( action + ":" + id ), () => null );
            Check( await router.ExecuteAsync( "toggle-panel:module-glossary" ) is null && selected == pane );
            Check( await router.ExecuteAsync( "tool:hide:module-glossary" ) is null && selected == "hide:" + pane );
            Check( !router.HasHandler( "toggle-panel:module-other" ) && !router.HasHandler( "tool:hide:module-other" ) );
            return;

            Task Select( string id )
            {
                selected = id;
                return Task.CompletedTask;
            }
        } );

        // #646 and #632 (31a8580e). A pane name needs an explicit focus command in one of the two original groups.
        await Test( "Focus dispatch awaits exactly the seven default panes and ignores hidden panels",
            async () =>
        {
            CommandRegistry<ICommandDeclaration> router = new( () => null, () => [] );
            TaskCompletionSource ready = new();
            List<string> selected = [];
            PanelFocusCommands.Register( router, pane =>
            {
                selected.Add( pane );
                return ready.Task;
            } );
            var navigation = PanelFocusCommands.Navigation;
            var tools = PanelFocusCommands.Tools;
            Check( navigation is [ { Id: "focus-changes" }, { Id: "focus-book" } ] );
            Check( tools.Select( item => item.Id ).SequenceEqual( [ "focus-inspector", "focus-correction", "focus-validation", "focus-find", "focus-pdf-alignment" ] ) );
            Check( tools.Single( item => item.Key is not null ) is { Id: "focus-find", Key: ConsoleKey.F, ExplorerOnly: false } );
            foreach ( var ( pane, _ ) in WorkspaceDockingState.AdditionalPanes )
            {
                Check( !router.HasHandler( "focus-" + pane ) );
            }
            foreach ( var item in navigation.Concat( tools ) )
            {
                Check( !router.HasHandler( item.Id + "-extra" ) );
                var pending = router.ExecuteAsync( item.Id );
                if ( selected.Count == 1 )
                {
                    Check( !pending.IsCompleted );
                    ready.SetResult();
                }
                Check( await pending is null );
            }
            Check( selected is [ WorkspaceDockingState.ChangesPane, WorkspaceDockingState.BookPane, WorkspaceDockingState.InspectorPane,
                WorkspaceDockingState.CorrectionPane, WorkspaceDockingState.ValidationPane, WorkspaceDockingState.FindPane, WorkspaceDockingState.PdfAlignmentPane ] );
        } );

        // #646 and #648. Automatic layout clears manual pins in the current workspace before reflow.
        await Test( "Panel layout reads current columns and resets only the active view's preferences",
            async () =>
        {
            var session = new EditingSession();
            var state = session.Workspace;
            state.NavigatorPinned = true;
            state.InspectorPinned = true;
            state.InspectorHidden = true;
            state.RibbonCollapsed = true;
            using var scope = new SessionScope<EditingSession>( factory, session );
            var view = scope.Find<ShellSession>();
            CommandRegistry<ICommandDeclaration> router = new( () => null, () => [] );
            var columns = false;
            List<string> operations = [];
            TaskCompletionSource hiding = new();
            PanelLayoutCommands layout = new( () => view, () => columns, key => "sr " + key );
            layout.Register( router,
                new( collapse => state.RibbonCollapsed = collapse,
                    Apply,
                    () => operations.Add( "dock" ),
                    () => hiding.Task,
                    () => operations.Add( "balance" ),
                    () => operations.Add( "divider" ),
                    () => operations.Add( "refresh" ),
                    operations.Add ) );
            Check( PanelLayoutCommands.Outline.Single() is { Key: ConsoleKey.F5, ExplorerOnly: true } );
            Check( PanelLayoutCommands.Ribbon.Single() is { Key: ConsoleKey.F1, ExplorerOnly: false } );
            foreach ( var item in PanelLayoutCommands.Columns )
            {
                Check( await router.ExecuteAsync( item.Id ) == "sr ShowAtLeastTwoSourceColumnsFirst" );
            }
            Check( operations.Count == 0 );
            columns = true;
            string[] layoutChanges = [ "balance-source-columns", "focus-source-divider", "tool-docking", "auto-panels" ];
            foreach ( var id in layoutChanges )
            {
                Check( await router.ExecuteAsync( id ) is null, id );
            }
            Check( state.RibbonCollapsed && operations is [ "balance", "divider", "dock", "apply", "sr AutomaticPanelLayoutRestoredUsePanelsOrSearchCommands" ] );
            Check( await router.ExecuteAsync( "collapse-ribbon" ) is null && !state.RibbonCollapsed );
            Check( await router.ExecuteAsync( "refresh-outline" ) is null );
            Check( operations is [ .., "refresh", "sr BookOutlineRefreshedFromCurrentDrafts" ] );
            var pending = router.ExecuteAsync( "hide-inspector" );
            Check( !pending.IsCompleted );
            hiding.SetResult();
            Check( await pending is null );
            scope.Dispose();
            Check( await router.ExecuteAsync( "collapse-ribbon" ) == "sr WorkspaceNotIncluded" && !state.RibbonCollapsed );
            return;

            void Apply()
            {
                Check( state is { NavigatorPinned: false, InspectorPinned: false, InspectorHidden: false } );
                operations.Add( "apply" );
            }
        } );
        // #646 and #651. The project menu must not save a replacement session or revert a new path after a picker.
        await Test( "Project menu choices belong to the current session and saved path",
            async () =>
        {
            EditingSession active = new();
            var path = "first";
            var destination = new TaskCompletionSource<string?>( TaskCreationOptions.RunContinuationsAsynchronously );
            var confirmation = new TaskCompletionSource<bool>( TaskCreationOptions.RunContinuationsAsynchronously );
            CommandRouter router = new( () => null, () => [] );
            ProjectLifecycleCommands commands = new( () => active, () => path, session => ReferenceEquals( session, active ), () => confirmation.Task );
            List<string> writes = [];
            List<string> reads = [];
            commands.Register( router,
                new( _ => Done(),
                    _ => destination.Task,
                    name =>
            {
                writes.Add( name );
                return Task.CompletedTask;
            },
                    name =>
            {
                reads.Add( name );
                return Task.CompletedTask;
            },
                    () => null,
                    _ => Done(),
                    "PDF" ) );
            Check( ProjectLifecycleCommands.Definitions.All( entry => router.HasHandler( entry.Id ) ) );
            var save = router.ExecuteAsync( "save-project-as" );
            active = new();
            destination.SetResult( "second" );
            Check( await save is null && writes.Count == 0 );
            var revert = router.ExecuteAsync( "revert-project" );
            path = "third";
            confirmation.SetResult( true );
            Check( await revert is null && reads.Count == 0 );
            Check( await router.ExecuteAsync( "revert-project" ) is null && reads is [ "third" ] );
        } );

        // #317, #648 and #651. A newer draft can replace a pending one without changing the count in the prompt.
        await Test( "Removing the revision requires fresh confirmation after a draft changes",
            async () =>
        {
            var session = new EditingSession();
            var book = await BookAsync();
            session.SetBook( BookSide.Revision, book );
            var draft = session.Open( BookSide.Revision, "first.xhtml" );
            session.UpdateDraft( draft, "<first" );
            List<BookSide> shown = [];
            var captures = 0;
            BookSources sources = new( () => session, new(), () => captures ++, () => throw new InvalidOperationException(), side =>
            {
                shown.Add( side );
                return Task.CompletedTask;
            } );
            var result = await sources.RemoveAsync( BookSide.Revision, ( _, _ ) =>
            {
                session.UpdateDraft( draft, "<second" );
                return Task.FromResult( ConfirmationChoice.Discard );
            } );
            Check( result is null && captures == 0 && shown.Count == 0 );
            Check( session.Project.After == book && draft is { Draft: "<second", Modified: true } );
            result = await sources.RemoveAsync( BookSide.Revision, ( _, _ ) => Task.FromResult( ConfirmationChoice.Discard ) );
            Check( result is not null && captures == 1 && shown is [ BookSide.Revision ] );
            Check( session.Project.After is null && !session.HasDrafts );
        } );

        // #646, fdbeb901 and the Apply/Save/Export contract. All writers share the busy gate, including dictionary export.
        await Test( "File commands cannot overlap dictionary writes and return to the same valid draft",
            async () =>
        {
            var session = new EditingSession();
            var ( draft, pending ) = await AddPendingDraftAsync( session );
            Check( draft is { Modified: true, Error: null } );
            // #651 and #671. File operations must explain a busy project even when the App catalog is absent.
            Check( new FileCommandRules().Unavailable( FileCommandRules.Save, FileWrite.Project, session, new() ) == ShellText.WaitForTheProjectSaveToFinish );
            FileCommandRules rules = new( key => "sr " + key, ( template, _ ) => template );
            var validation = new ValidationCheck();
            var writes = new FileWriteState();
            string[] commits = [ FileCommandRules.Apply, FileCommandRules.Save, FileCommandRules.Export ];
            foreach ( var kind in Enum.GetValues<FileWrite>() )
            {
                TaskCompletionSource finish = new();
                var write = writes.Begin( kind, () => finish.Task );
                Check( writes.InProgress && writes.Active == kind && !write.IsCompleted );
                foreach ( var id in commits )
                {
                    var refusal = rules.Unavailable( id, writes.Active, session, validation );
                    Check( refusal is not null );
                    if ( kind == FileWrite.ProofingDictionary )
                    {
                        Check( refusal == "sr WaitForTheCurrentFileWriteToFinish" );
                    }
                }
                finish.SetResult();
                await write;
                writes.End();
                foreach ( var id in commits )
                {
                    Check( rules.Unavailable( id, writes.Active, session, validation ) is null, id );
                }
            }
            Check( draft.Draft == pending && draft.Modified && writes is { InProgress: false, Pending: null } );
        } );

        // #646, #648 and #471. Resolve the side at dispatch, keep the pending picker and surface the first blocking draft.
        await Test( "Opening and removing book sources uses exact sides and export follows live validation",
            async () =>
        {
            var session = new EditingSession();
            using var scope = new SessionScope<EditingSession>( factory, session );
            var writes = new FileWriteState();
            var validation = new ValidationCheck();
            FileCommandRules rules = new( key => key, ( template, args ) => template + " " + string.Join( " ", args ) );
            ProjectFileCommands files = new( scope.Find<ShellSession>, writes, () => validation, rules );
            CommandRegistry<ICommandDeclaration> router = new( () => null, () => [] );
            TaskCompletionSource picker = new();
            List<string> calls = [];
            files.Register( router,
                new( side => Track( "open " + side ),
                    side => Track( "remove " + side ),
                    () => Track( "pdf" ),
                    () => Track( "project" ),
                    () => Track( "save" ),
                    () => Track( "export" ),
                    () => Track( "ready" ),
                    Track,
                    calls.Add ) );
            Check( ProjectFileCommands.Shortcut( "open-revision" ) == ConsoleKey.O && ProjectFileCommands.Shortcut( "save" ) == ConsoleKey.S );
            Check( !router.HasHandler( "open-pdf-more" ) && ProjectFileCommands.Shortcut( "save-as" ) is null );
            Check( await router.ExecuteAsync( "remove-original-source" ) == "NoBookSelected" );
            Check( await router.ExecuteAsync( "save" ) == "OpenABookOrSourcePDFBeforeSavingA" );
            // #681. Shell supplies the write refusal. The Findings suite covers the three format bindings.
            Check( !router.HasHandler( "report-html" ) && rules.ReportUnavailable( writes.Active, validation ) == "OpenARevisionAndRunValidationBeforeExportingIts" );
            var opening = router.ExecuteAsync( "open-original" );
            Check( !opening.IsCompleted && calls is [ "open Original" ] );
            picker.SetResult();
            Check( await opening is null );
            session.SetBook( BookSide.Original, await BookAsync() );
            session.SetBook( BookSide.Revision, await BookAsync() );
            string[] available = [ "open-revision", "open-pdf", "open-project", "save", "export", "publication-readiness",
                "remove-revision-source", "remove-original-source" ];
            foreach ( var id in available )
            {
                Check( await router.ExecuteAsync( id ) is null, id );
            }
            Check( calls is [ "open Original", "open Revision", "pdf", "project", "save", "export", "ready", "remove Revision", "remove Original" ] );
            var draft = session.Open( BookSide.Revision, "first.xhtml" );
            session.UpdateDraft( draft, "<html" );
            var block = await router.ExecuteAsync( "export" );
            Check( block == "FixOrDiscardTheInvalidDraftInBefore first.xhtml BeforeExportingFragment" );
            Check( await router.ExecuteAsync( "show-blocking-error" ) is null );
            Check( calls[ ^ 1 ] == "FixOrDiscardTheInvalidDraftInBefore first.xhtml BeforeSavingFragment" && draft.Draft == "<html" );
            return;

            Task Track( string call )
            {
                calls.Add( call );
                return picker.Task;
            }
        } );
        // #646 and TD-84. A previous book path can survive PDF focus. Refuse discard without losing its valid or broken draft.
        await Test( "Discard only targets a writable active book and waits for the refresh after a successful reset",
            async () =>
        {
            var session = new EditingSession();
            session.SetBook( BookSide.Revision, await BookAsync() );
            using var scope = new SessionScope<EditingSession>( factory, session );
            var buffer = session.Open( BookSide.Revision, "first.xhtml" );
            var original = buffer.Draft;
            session.UpdateDraft( buffer, "<html" );
            var writes = new FileWriteState();
            var pdf = true;
            CommandRegistry<ICommandDeclaration> router = new( () => null, () => [] );
            TaskCompletionSource refresh = new();
            var drafts = Commands( scope, writes, () => pdf );
            drafts.Register( router, new( Done, Done, Done, () => refresh.Task, _ => Done() ) );
            const string discard = "discard-draft";
            Check( await router.ExecuteAsync( discard ) == "sr TheActiveResourceHasNoDraftToDiscard" );
            pdf = false;
            await writes.Begin( FileWrite.ProofingDictionary, Done );
            Check( await router.ExecuteAsync( discard ) == "sr WaitForTheCurrentFileWriteToFinish" );
            Check( buffer is { Draft: "<html", Modified: true } );
            writes.End();
            var pending = router.ExecuteAsync( discard );
            Check( !pending.IsCompleted && !buffer.Modified && buffer.Draft == original );
            refresh.SetResult();
            Check( await pending is null && router.Unavailable( discard ) is not null );
            scope.Dispose();
            Check( await router.ExecuteAsync( "undo" ) == "sr WorkspaceNotIncluded" );
        } );

        // #646, #471 and #632. The session group uses exact keys and keeps Apply All independent of the current selection.
        await Test( "Draft history and pending changes follow live state with distinct shortcuts and selection scope",
            async () =>
        {
            var session = new EditingSession();
            using var scope = new SessionScope<EditingSession>( factory, session );
            var drafts = Commands( scope, new(), () => false );
            CommandRegistry<ICommandDeclaration> router = new( () => null, () => [] );
            List<string> calls = [];
            drafts.Register( router,
                new( () => Call( "open" ), () => Call( "selected" ), () => Call( "all" ), Done,
                    redo => Call( redo ? "redo" : "undo" ) ) );
            Check( DraftCommands.Shortcut( "undo" ) == ( ConsoleKey.Z, false ) && DraftCommands.Shortcut( "redo" ) == ( ConsoleKey.Z, true ) );
            Check( DraftCommands.Shortcut( "apply-drafts" ) == ( ConsoleKey.Enter, false ) && !router.HasHandler( "apply-drafts-more" ) );
            Check( await router.ExecuteAsync( "drafts" ) == "sr OpenARevisionEPUBFirst" );
            session.SetBook( BookSide.Revision, await BookAsync() );
            Check( await router.ExecuteAsync( "drafts" ) is null );
            Check( await router.ExecuteAsync( "apply-selected-drafts" ) == "sr NoPendingDrafts" );
            var draft = session.Open( BookSide.Revision, "first.xhtml" );
            session.UpdateDraft( draft, draft.Draft + "\n" );
            // #651 and #654. Both editor menus must stop addressing a draft when the workspace is replaced.
            Check( HistoryControls.MenuStep( session, draft, false ).Scope == HistoryScope.Draft );
            Check( !HistoryControls.MenuStep( new EditingSession(), draft, false ).CanStep );
            Check( await router.ExecuteAsync( "apply-selected-drafts" ) is null );
            Check( await router.ExecuteAsync( "apply-drafts" ) is null );
            Check( await router.ExecuteAsync( "undo" ) is null );
            await session.StepHistoryAsync( draft, false );
            Check( await router.ExecuteAsync( "redo" ) is null );
            Check( calls is [ "open", "selected", "all", "undo", "redo" ] );
            return;

            Task Call( string action )
            {
                calls.Add( action );
                return Done();
            }
        } );
        return Complete();
    }

    private static DraftCommands Commands( SessionScope<EditingSession> scope, FileWriteState writes, Func<bool> pdfFocused ) =>
        new( scope.Find<ShellSession>, writes, () => new(), new( Translate, ( template, _ ) => template ), pdfFocused, () => null, Translate );

    private static string Translate( string key ) => "sr " + key;

    private static Task Done() => Task.CompletedTask;

    // #651. Both replacement and file locking preserve the exact pending edit during confirmation.
    private static async Task<( SourceBuffer Buffer, string Pending )> AddPendingDraftAsync( EditingSession session )
    {
        session.SetBook( BookSide.Revision, await BookAsync() );
        var draft = session.Open( BookSide.Revision, "first.xhtml" );
        var pending = draft.Draft + "\n";
        session.UpdateDraft( draft, pending );
        return ( draft, pending );
    }

    private static Task<Book> BookAsync() => ChapterBook( ( "first.xhtml", "<p>Text</p>" ) );
}
