using System.Collections.Immutable;
using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Styling;
using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.Core;
using Vipl.BookProof.Modules;
using Vipl.BookProof.Ribbon;
using Vipl.BookProof.Shell.Dialogs;
using Vipl.BookProof.Shell.Docking;
using Vipl.BookProof.Shell.Localization;
using Vipl.BookProof.Shell.Panels;
using Vipl.BookProof.Shell.Preferences;
using Vipl.BookProof.Shell.Routing;
using Vipl.BookProof.Shell.Status;
using Vipl.BookProof.Shell.Themes;
using Vipl.BookProof.TestFixtures;
using Vipl.BookProof.UI.Controls;
using Vipl.BookProof.UI.Dialogs;
using Vipl.BookProof.UI.Localization;
using Vipl.BookProof.UI.Themes;
using Xunit;

namespace Vipl.BookProof.Shell.Tests;

// #651. AvaloniaFact keeps control creation, command dispatch and lease disposal on the UI thread across awaits.
public sealed partial class ShellSuite() : ModuleBookFixture<ServiceProvider>( () => ModuleComposition.Build( new ServiceCollection(), [ new ShellModule() ] ) )
{
    private IServiceScopeFactory Factory => Services.GetRequiredService<IServiceScopeFactory>();

    private static readonly WorkspaceDescriptor EditLayout = WorkspaceCatalog.LegacyLayout( WorkMode.Edit );
    private static readonly WorkspaceDescriptor CompareLayout = WorkspaceCatalog.LegacyLayout( WorkMode.Compare );

    [ Fact( DisplayName = "Project menu sections retain their independent placement ranks and localized captions" ) ]
    public void RegistersProjectMenuPlacements()
    {
        Assert.Equal( [ ( "project", 10 ), ( "save", 20 ), ( "sources", 30 ), ( "application", 40 ) ],
            Services.GetServices<ApplicationMenuSection>().Select( section => ( section.Id, section.Order ) ) );
        var commands = Services.GetServices<MenuPlacement>().Where( placement => placement.Section != ApplicationMenuSection.Settings ).ToArray();
        Assert.Equal( [
            ( "project", "new-project", 10 ),
            ( "project", "open-project", 20 ),
            ( "project", "open-revision", 30 ),
            ( "project", "close-project", 40 ),
            ( "save", "save", 10 ),
            ( "save", "save-project-as", 20 ),
            ( "save", "save-project-copy", 25 ),
            ( "save", "export", 30 ),
            ( "save", "export-xhtml", 40 ),
            ( "sources", "open-original", 10 ),
            ( "sources", "open-pdf", 20 ),
            ( "application", "project-properties", 10 ),
            ( "application", "revert-project", 20 ),
            ( "application", "settings", 30 ) ],
            commands.Select( placement => ( placement.Section, placement.Command, placement.Order ) ) );
        Assert.Equal( [
            ShellText.NewProject,
            ShellText.OpenProject,
            ShellText.OpenEpub,
            ShellText.CloseProject,
            ShellText.SaveProject,
            ShellText.SaveProjectAs,
            ShellText.SaveProjectCopy,
            ControlsText.ExportEPUB,
            ShellText.ExportXhtml,
            ShellText.OpenOriginalBook,
            ShellText.OpenOriginalPDF,
            ShellText.ProjectProperties,
            ShellText.RevertProject,
            ShellText.Settings ],
            commands.Select( placement => placement.Label() ) );
    }

    // #647 and #652. A custom menu can outlive a feature. Only installed commands appear, in placement order.
    [ AvaloniaFact( DisplayName = "Context menus retain unavailable definitions but omit absent commands" ) ]
    public void InstalledContextCommands()
    {
        CommandDefinition[] definitions = [ new( "save", "Save", "File" ), new( "open", "Open", "File", MissingHandlerReason: "offline" ) ];
        var catalog = definitions.ToDictionary( definition => definition.Id, StringComparer.Ordinal );
        ContextCommandGroup files = new( null, null, "open", "print", "save" );
        Assert.True( files.Installed( catalog ).SequenceEqual( definitions.Reverse() ) );
        Assert.Empty( new ContextCommandGroup( "Print", null, "print" ).Installed( catalog ) );
    }

    // #646 and #652. F5 belongs to the explorer alone. An absent file module leaves no empty group.
    [ AvaloniaFact( DisplayName = "Explorer shortcuts and file actions follow the installed catalog" ) ]
    public void ExplorerShortcuts()
    {
        CommandDefinition[] definitions = [ new( "refresh-outline", "Refresh", "Book", new( Key.F5, Scope: ShortcutScope.Explorer ) ) ];
        CommandRouter router = new( () => null, () => definitions );
        KeyEventArgs refresh = new()
        {
            Key = Key.F5
        };
        Assert.True( router.Shortcut( refresh ) is null && router.Shortcut( refresh, true ) is null );
        Assert.Equal( "refresh-outline", router.ExplorerShortcut( refresh ) );
        Assert.True( router.ExplorerShortcut( new()
        {
            Key = Key.F5,
            KeyModifiers = KeyModifiers.Alt
        } ) is null );
        List<string> tracked = [];
        var menu = ContextMenuCommands.Explorer( definitions, [ ( "file-rename", "Rename" ) ], ( id, _ ) => tracked.Add( id ) );
        Assert.True( tracked is [ "refresh-outline" ] && menu.Items.Single() is MenuItem { InputGesture.Key: Key.F5 } );
    }

    // #646 and #681. A refused write reveals its finding only after the document and file gates reopen.
    [ AvaloniaFact( DisplayName = "Workspace dispatch waits for file writes and reveals a blocked export without running it" ) ]
    public async Task WorkspaceDispatch()
    {
        CommandRouter router = new( () => null, () => [] );
        InputGate inputs = new();
        FileWriteState writes = new();
        List<string> revealed = [];
        router.Register( ProjectFileCommands.Export, () => Task.FromException( new InvalidOperationException() ), () => "invalid" );
        Button export = new();
        using ( inputs.Lock( export ) )
        {
            Assert.True( await Export() == ShellText.WaitForTheDocumentChangeToFinish );
            // #651, build 1805. Force a continuation before the lease restores the control.
            await writes.Begin( FileWrite.Project, async () => await Task.Yield() );
            Assert.False( export.IsEnabled );
            Assert.True( await Export() == ShellText.AFileWriteIsInProgressNewEditsRemain );
            writes.End();
        }

        Assert.True( export.IsEnabled );
        Assert.Empty( revealed );
        Assert.True( await Export() is null && revealed is [ "invalid" ] );
        return;
        Task<string?> Export() => router.DispatchAsync( ProjectFileCommands.Export, writes, inputs, () => "problem", reason =>
        {
            revealed.Add( reason );
            return Task.CompletedTask;
        } );
    }

    // #646 and #651. The initial catalog and controls created for a live view use the same dispatch path.
    [ AvaloniaFact( DisplayName = "Menu, ribbon and later buttons dispatch their own placed IDs once" ) ]
    public void PlacementRouting()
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
        placements.Attach( "bookmark", later, dispatched.Add );
        ribbon.RaiseEvent( new( Button.ClickEvent ) );
        menu.RaiseEvent( new( MenuItem.ClickEvent ) );
        later.RaiseEvent( new( Button.ClickEvent ) );
        Assert.True( dispatched is [ "read", "read", "bookmark" ] );
    }

    // #646 and TD-82 (#635). A command can appear on multiple pages and in a menu. Re-evaluate
    // its predicate once and honor the controls installed at refresh time, including late placements.
    [ AvaloniaFact( DisplayName = "One availability read updates every current placement and skips unplaced commands" ) ]
    public void PlacementAvailability()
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
        Assert.True( reads == 1 && controls[ "placed" ].All( c => !c.IsEnabled && Equals( ToolTip.GetTip( c ), "busy" ) ) );
        var removed = controls[ "placed" ][ 0 ];
        controls[ "placed" ][ 0 ] = new Button();
        reason = null;
        placements.Refresh( [ "placed" ], _ => "help" );
        Assert.True( reads == 2 && !removed.IsEnabled && controls[ "placed" ].All( c => c.IsEnabled && Equals( ToolTip.GetTip( c ), "help" ) ) );
    }

    // #709. V18 keeps a command visible when it cannot run and says why. The tip gives the reason that command search gives, only while
    // it is open, so the caption with its shortcut and a toggle's own text stay as they were.
    [ AvaloniaFact( DisplayName = "The tip of a command that cannot run gives the reason under its caption" ) ]
    public void ExplainsUnavailableCommand()
    {
        var reason = "Open a book first";
        CommandRouter router = new( () => null, () => [] );
        router.Register( "read", () =>
        {
        }, () => reason );
        Button button = new();
        ToolTip.SetTip( button, "Read (F5)" );
        CommandPlacements placements = new( router, new Dictionary<string, List<Control>>
        {
            [ "read" ] = [ button ]
        }, ( _, name, _ ) => name );
        placements.Attach( _ =>
        {
        } );
        // This host has no layer for popups: the tip is read and refused at the last moment before it would open.
        object? shown = null;
        ToolTip.AddToolTipOpeningHandler( button, ( _, opening ) =>
        {
            shown = ToolTip.GetTip( button );
            opening.Cancel = true;
        } );
        placements.Refresh( [ "read" ] );
        Assert.Equal( "Read (F5)", ToolTip.GetTip( button ) );
        Assert.True( ToolTip.GetShowOnDisabled( button ) );
        Assert.Equal( "Read (F5)" + Environment.NewLine + reason, OpenTip() );
        Assert.Equal( "Read (F5)", ToolTip.GetTip( button ) );

        reason = null;
        placements.Refresh( [ "read" ] );
        Assert.Equal( "Read (F5)", OpenTip() );
        return;

        object? OpenTip()
        {
            ToolTip.SetIsOpen( button, true );
            Assert.False( ToolTip.GetIsOpen( button ) );
            return shown;
        }
    }

    // #573 and #651: both single-view orientations use the smaller dimension for touch at the 600 dp boundary.
    [ AvaloniaFact( DisplayName = "Workspace form factors use the touch breakpoint and preserve wide desktop layouts" ) ]
    public void TouchBreakpoint()
    {
        Assert.Equal( WorkspaceFormFactor.Tablet, WorkspaceFormFactors.Classify( new( 600, 900 ), true ) );
        Assert.Equal( WorkspaceFormFactor.Phone, WorkspaceFormFactors.Classify( new( 900, 599 ), true ) );
        Assert.Equal( WorkspaceFormFactor.Phone, WorkspaceFormFactors.Classify( new( 599, 900 ), false ) );
        Assert.Equal( WorkspaceFormFactor.Desktop, WorkspaceFormFactors.Classify( new( 900, 599 ), false ) );
    }

    // #573 and #649: a module states the touch and phone values of its own metrics, and a view gets them together with the shared ones.
    [ AvaloniaFact( DisplayName = "A form factor gives a view the touch values of the shared layout and of the modules" ) ]
    public void FormFactorCollectsModules()
    {
        using ShellThemes themes = new();
        // #709, run 52205337800. Shell owns the document rows and enlarges the tab strip on touch screens.
        var rows = StudioLayout.Rows( "Document.Rows" );
        Assert.True( rows.Count == 4 && rows[ 0 ].Height == new GridLength( 32 ) );
        Assert.Equal( new Thickness( 8, 4 ), StudioLayout.Metric<Thickness>( "Ribbon.TabPadding" ) );
        Assert.Equal( new Thickness( 4, 0 ), StudioLayout.Metric<Thickness>( "Ribbon.HeaderMargin" ) );
        ResourceDictionary view = [];
        WorkspaceFormFactors.Apply( view, WorkspaceFormFactor.Tablet );
        Assert.Equal( "44,*,5,150", Value( "Document.Rows" ) );
        Assert.Equal( new Thickness( 12, 6 ), Value( "Ribbon.TabPadding" ) );
        Assert.Equal( new Thickness( 8, 0 ), Value( "Ribbon.HeaderMargin" ) );
        Assert.True( Value( "Command.MinHeight" ) is 40d && Value( "Dock.Menu.MinHeight" ) is 40d && Value( "Shell.SingleToolPanel" ) is null );
        WorkspaceFormFactors.Apply( view, WorkspaceFormFactor.Phone );
        Assert.True( Value( "Dock.Menu.MinHeight" ) is 40d && Value( "Workspace.PhoneMinimumWidth" ) is 320d && Value( "Shell.SingleToolPanel" ) is true );
        WorkspaceFormFactors.Apply( view, WorkspaceFormFactor.Desktop );
        Assert.Empty( view.MergedDictionaries );
        return;

        object? Value( string name ) => view.TryGetResource( "Studio.Layout." + name, null, out var value ) ? value : null;
    }

    // #709. V18 help is the default only. A workspace can bind F1 and source shortcuts remain local.
    [ AvaloniaFact( DisplayName = "Keyboard help respects custom F1 bindings and the ribbon modifier" ) ]
    public void KeyboardHelpRespectsBindings()
    {
        CommandDefinition[] catalog = [];
        var router = new CommandRouter( () => null, () => catalog );
        var help = new KeyEventArgs
        {
            Key = Key.F1
        };
        Assert.Equal( "command-search", router.Shortcut( help ) );
        Assert.Null( router.Shortcut( help, true ) );
        Assert.Null( router.Shortcut( new KeyEventArgs
        {
            Key = Key.F1,
            KeyModifiers = KeyModifiers.Shift
        } ) );
        catalog = [ new( "workspace-help", "Help", "Workspace", new( Key.F1 ) ) ];
        Assert.Equal( "workspace-help", router.Shortcut( help ) );
    }

    // #646 and #651: shortcuts and palette results resolve against this window's contributed catalog, including replacements.
    [ AvaloniaFact( DisplayName = "A shell router resolves workspace and source bindings against its current catalog" ) ]
    public void SourceBindings()
    {
        CommandDefinition[] catalog = [ new( "workspace-action", "Workspace", "Commands", new( Key.F6 ) ), new( "source-action", "Source", "Commands", new( Key.F6, Scope: ShortcutScope.Source ) ) ];
        var router = new CommandRouter( () => null, () => catalog );
        var press = new KeyEventArgs
        {
            Key = Key.F6
        };
        Assert.True( router.Shortcut( press ) == "workspace-action" && router.Shortcut( press, true ) == "source-action" );
        catalog = [ catalog[ 1 ] ];
        Assert.True( router.Shortcut( press ) is null && router.Shortcut( press, true ) == "source-action" );
        Assert.True( router.Search( "", [] ) is [ { Id: "source-action" } ] );
    }

    // #648 and #651. A replacement session may reuse both the path and the draft version in the open dialog.
    [ AvaloniaFact( DisplayName = "History refuses a pending choice after the window changes session" ) ]
    public async Task HistoryChoice()
    {
        var session = new EditingSession();
        CommandRegistry<ICommandDeclaration> router = new( () => null, () => [] );
        TaskCompletionSource<HistoryDirection?> answer = new();
        string? status = null;
        var history = new HistoryCommand( () => session, () => null, _ => answer.Task, _ => throw new InvalidOperationException(), message => status = message );
        history.Register( router );
        Assert.True( router.Unavailable( "history" ) is not null );
        var book = await ChapterBook( ( "page.xhtml", "<p>Original</p>" ) );
        session.SetBook( BookSide.Revision, book );
        var pending = router.ExecuteAsync( "history" );
        Assert.False( pending.IsCompleted );
        session = new();
        session.SetBook( BookSide.Revision, book );
        answer.SetResult( HistoryDirection.Undo );
        Assert.True( await pending is null && status == ShellText.HistoryContextChanged );
    }

    // #647 and #651. The same panel must follow a replacement session without rebuilding the window.
    [ AvaloniaFact( DisplayName = "History panel commands and draft rows follow the current session" ) ]
    public async Task HistoryPanel()
    {
        var definition = Services.GetServices<PanelDefinition>().OfType<PanelDefinition<PanelHost<INameScope, Button>, Control>>().Single( panel => panel.Id == "history" );
        var session = new EditingSession();
        List<string> commands = [];
        var view = definition.Create( new( new NameScope(), ( id, _, _ ) =>
        {
            commands.Add( id );
            return new Button();
        }, () => session, () => null ) );
        var panel = ( StackPanel ) view.Content;
        var rows = panel.Children.OfType<ListBox>().Single();
        view.Refresh( session.Workspace );
        Assert.True( commands.SequenceEqual( [ "undo", "redo", "history" ] ) && rows.Items.Count == 0 );
        session = new();
        session.SetBook( BookSide.Revision, await ChapterBook( ( "page.xhtml", "<p>First</p>" ) ) );
        session.Open( BookSide.Revision, "page.xhtml" );
        view.Refresh( session.Workspace );
        var snapshot = session.CaptureHistory( null );
        Assert.True( panel.Children.OfType<TextBlock>().Single().Text == HistoryPresentation.Summary( snapshot ) );
        Assert.True( rows.Items.Count == 1 && rows.Items.OfType<string>().SequenceEqual( HistoryPresentation.DraftRows( snapshot ) ) );
    }

    // #648 and #634. A save keeps the edit version. Each window decides independently which deliveries still matter.
    [ AvaloniaFact( DisplayName = "A saved session drops queued edits and a retired window receives no further changes" ) ]
    public void SavedSessionClosing()
    {
        var session = new EditingSession();
        var queued = new Queue<Action>();
        var seen = new List<SessionChangeKind>();
        var live = true;
        using var first = new SessionObservation( session, Open, queued.Enqueue, _ => live, change => seen.Add( change.Kind ) );
        using var second = new SessionObservation( session, Open, queued.Enqueue, _ => true, _ => throw new InvalidOperationException() );
        Assert.False( ReferenceEquals( first.Participants.Find<ShellSession>(), second.Participants.Find<ShellSession>() ) );
        session.Touch();
        session.MarkSaved();
        second.Dispose();
        Assert.True( second.Participants.Find<ShellSession>() is null );
        while ( queued.TryDequeue( out var deliver ) )
        {
            deliver();
        }

        Assert.True( seen.SequenceEqual( [ SessionChangeKind.Saved ] ) );
        session.Touch();
        live = false;
        queued.Dequeue()();
        Assert.True( queued.Count == 0 && seen.Count == 1 );
        return;

        SessionScope<EditingSession> Open( EditingSession current ) => new( Factory, current );
    }

    // #651: a pending import belongs to this workspace. A close during either await leaves the kept list alone.
    [ AvaloniaFact( DisplayName = "Closing during portable workspace import cannot overwrite the kept definition" ) ]
    public async Task PortableWorkspaceImport()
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
        var library = new WorkspaceLibrary( () => [ saved ], _ =>
        {
            writes ++;
            return true;
        }, _ => true, () => closed );
        await library.ImportAsync( "desk.bpworkspace", _ =>
        {
            closed = true;
            return Task.FromResult( bytes );
        }, Resolve );
        Assert.True( writes == 0 && choices == 0 );
        closed = false;
        await library.ImportAsync( "desk.bpworkspace", _ => Task.FromResult( bytes ), Resolve );
        Assert.True( writes == 0 && choices == 1 );
        return;
        Task<ConfirmationChoice> Resolve( string name )
        {
            Assert.True( name == saved.Name );
            choices ++;
            closed = true;
            return Task.FromResult( ConfirmationChoice.Replace );
        }
    }

    // #651 and #573. A phone keeps the selected visible tool and falls back in navigator, inspector, bottom order.
    [ AvaloniaFact( DisplayName = "A compact workspace shows one available tool region without changing the saved layout" ) ]
    public void CompactWorkspace()
    {
        Assert.True( WorkspacePanelLayout.SinglePanel( false, false, true, DockRegion.Right ) == ( true, false, true ) );
        Assert.True( WorkspacePanelLayout.SinglePanel( false, false, true, DockRegion.Bottom ) == ( true, true, false ) );
        Assert.True( WorkspacePanelLayout.SinglePanel( false, false, false, DockRegion.Bottom ) == ( false, true, true ) );
        Assert.True( WorkspacePanelLayout.SinglePanel( true, false, true, DockRegion.Left ) == ( true, false, true ) );
        Assert.True( WorkspacePanelLayout.SinglePanel( true, true, true, null ) == ( true, true, false ) );
    }

    // #573, criterion 3. The tools below the document leave their height to the typing above the on-screen keyboard. They stay open at their
    // height, take no key while nobody sees them, and answer a command that asks for one of them.
    [ AvaloniaFact( DisplayName = "Folded bottom tools stay open at their height and unfold when a command asks for one" ) ]
    public void FoldsBottomTools()
    {
        ArrangePanels( ( panels, document, _, _ ) =>
        {
            StackPanel tools = new();
            document.Bottom.Content = tools;
            panels.SetBottom( true, 240 );
            panels.ToolsFolded = true;
            panels.Arrange<TestFloatingTool>( 1400, new(), null, false );
            var row = document.Root.RowDefinitions[ DocumentSurface.DocumentToolRow ];
            Assert.True( row is { Height.Value: 240, MaxHeight: 0 } && document.Bottom.IsVisible && !tools.IsVisible && !panels.BottomShown );
            panels.Show( DockRegion.Bottom, null );
            panels.Arrange<TestFloatingTool>( 1400, new(), null, false );
            Assert.True( row.Height.Value is 240 && double.IsPositiveInfinity( row.MaxHeight ) && tools.IsVisible && panels is { ToolsFolded: false, BottomShown: true } );
        } );
    }

    // #573, criteria 2, 3 and 4. Beside a panel, a phone held upright keeps 130 DIP for the document, which cut off its tab and the buttons of its
    // header. A panel under the document gives its height to the typing, as the bottom tools do.
    [ AvaloniaFact( DisplayName = "A phone held upright shows a side panel under the document, folds it for the typing and leaves its width to a wider view" ) ]
    public void StacksSidePanels()
    {
        ArrangePanels( ( panels, document, navigator, inspector ) =>
        {
            var body = ( Grid ) document.Root.Parent!;
            WorkspaceState state = new()
            {
                NavigatorPinned = true
            };
            WorkspaceFormFactors.Apply( body.Resources, WorkspaceFormFactor.Phone );
            Arrange( 390 );
            Assert.Equal( ( new Rect( 0, 0, 390, 300 ), new Rect( 0, 305, 390, 300 ), false ),
                ( document.Root.Bounds, navigator.Bounds, inspector.IsVisible ) );
            Assert.Equal( ( 200, 220 ), ( panels.NavigatorWidth, panels.InspectorWidth ) );

            panels.ToolsFolded = true;
            Arrange( 390 );
            Assert.Equal( ( 605, false ), ( document.Root.Bounds.Height, navigator.IsVisible ) );
            panels.Show( DockRegion.Left, null );
            Arrange( 390 );
            Assert.True( navigator is { IsVisible: true, Bounds.Height: 300 } );

            // The same phone held sideways has room beside the panel, also for the typing.
            panels.ToolsFolded = true;
            Arrange( 1300 );
            Assert.Equal( ( new Rect( 205, 0, 1095, 605 ), new Rect( 0, 0, 200, 605 ) ), ( document.Root.Bounds, navigator.Bounds ) );
            return;

            void Arrange( double width )
            {
                panels.Arrange<TestFloatingTool>( width, state, null, false );
                body.Measure( new( width, 605 ) );
                body.Arrange( new( 0, 0, width, 605 ) );
            }
        } );
    }

    /// <summary>The shared metrics and those of the shell, for the time of one test.</summary>
    private sealed class ShellThemes : IDisposable
    {
        private readonly IStyle[] _themes = [ new StudioMetrics(), new ShellModule().CreateStyles() ];

        internal ShellThemes() => Application.Current!.Styles.AddRange( _themes );

        public void Dispose() => Application.Current!.Styles.RemoveAll( _themes );
    }

    // #573. The mobile keyboard takes the space of the book tabs only while typing.
    [ AvaloniaFact( DisplayName = "Folding book tabs releases the row and unfolding restores the workspace height" ) ]
    public void FoldBookTabs()
    {
        ArrangePanels( ( _, document, _, _ ) =>
        {
            var strip = Assert.IsType<DockPanel>( document.Books.Parent );
            var row = document.Root.RowDefinitions[ 0 ];
            var expanded = row.Height;
            document.TabsFolded = true;
            document.FitTabs( document.Root );
            Assert.False( strip.IsVisible );
            Assert.Equal( new GridLength( 0 ), row.Height );
            document.TabsFolded = false;
            document.FitTabs( document.Root );
            Assert.True( strip.IsVisible );
            Assert.Equal( expanded, row.Height );
        } );
    }

    /// <summary>Runs a check on the panels around a document, with the metrics of the workspace.</summary>
    private static void ArrangePanels( Action<WorkspacePanelLayout, DocumentSurface, Border, Border> check )
    {
        using ShellThemes themes = new();
        Grid body = new()
        {
            ColumnDefinitions = new( "200,5,*,5,220" )
        };
        DocumentSurface document = new( new NameScope(), body );
        Border navigator = new();
        Border inspector = new();
        StudioControls.Place( body, navigator, 0 );
        StudioControls.Place( body, document.Root, 0, 2 );
        StudioControls.Place( body, inspector, 0, 4 );
        check( new( body, document, navigator, inspector, body ), document, navigator, inspector );
    }

    // #651 moves the tab-strip, hidden-region and insertion checks from GuiSuite.Docking (850b1229)
    // unchanged to the package that now chooses the destination. The desktop suite still exercises real drags.
    [ AvaloniaFact( DisplayName = "Dock drops choose the tab strip under the pointer or the nearest workspace edge and insert before the next header center" ) ]
    public void DockDrops()
    {
        var size = new Size( 1000, 800 );
        ( DockRegion, Rect )[] strips = [ ( DockRegion.Left, new Rect( 0, 0, 200, 600 ) ), ( DockRegion.Right, new Rect( 800, 0, 200, 600 ) ) ];
        Assert.True( DockDropTargets.RegionAt( new Point( 100, 100 ), size, strips ) == DockRegion.Left
            && DockDropTargets.RegionAt( new Point( 900, 100 ), size, strips ) == DockRegion.Right );
        Assert.Equal( DockRegion.Bottom, DockDropTargets.RegionAt( new Point( 500, 700 ), size, strips ) );
        Assert.True( DockDropTargets.RegionAt( new Point( 150, 500 ), size, [] ) == DockRegion.Left
            && DockDropTargets.RegionAt( new Point( 750, 100 ), size, [] ) == DockRegion.Right );
        Assert.Equal( DockRegion.Bottom, DockDropTargets.RegionAt( new Point( 500, 100 ), size, [] ) );
        Rect?[] headers = [ new Rect( 0, 0, 100, 20 ), null, new Rect( 200, 0, 100, 20 ) ];
        Assert.True( DockDropTargets.InsertionIndex( 10, headers ) == 0
            && DockDropTargets.InsertionIndex( 60, headers ) == 2
            && DockDropTargets.InsertionIndex( 260, headers ) == 3 );
    }

    // #651: closing a superseded report must leave the current status and its cancellation action intact.
    [ AvaloniaFact( DisplayName = "Cancel only the current status operation" ) ]
    public void StatusCancellation()
    {
        WorkProgress progress = new();
        var cancelled = 0;
        var prior = progress.Begin( WorkKind.Searching, "Old", () => cancelled -- );
        using var current = progress.Begin( WorkKind.Searching, "Current", () => cancelled ++ );
        prior.Dispose();
        Assert.True( progress.Running is [ { Label: "Current" } ] );
        Assert.True( progress.Cancel( WorkKind.Searching ) && !progress.Cancel( WorkKind.Searching ) );
        Assert.True( cancelled == 1 && !progress.IsRunning( WorkKind.Searching ) );
    }

    // TD-87 (#640): one idle wait replaces the feature hooks GUI tests awaited. It completes only when the last reported run
    // ends or is cancelled, never while a run of another kind, or a newer run of the same kind, is still reported.
    [ AvaloniaFact( DisplayName = "The idle wait completes only after the last reported run ends or is cancelled" ) ]
    public void StatusIdleWait()
    {
        WorkProgress progress = new();
        var cancels = 0;
        Assert.True( progress.WhenIdle().IsCompleted );
        var opening = progress.Begin( WorkKind.Opening, "Opening", () => cancels ++ );
        var search = progress.Begin( WorkKind.Searching, "Search", () => cancels ++ );
        var idle = progress.WhenIdle();
        var replaced = progress.Begin( WorkKind.Opening, "Newer opening", () => cancels ++ );
        opening.Dispose();
        search.Dispose();
        Assert.False( idle.IsCompleted );
        replaced.Dispose();
        Assert.True( idle.IsCompletedSuccessfully && progress.WhenIdle().IsCompleted );

        using var running = progress.Begin( WorkKind.Validating, "Validating", () => cancels ++ );
        var canceled = progress.WhenIdle();
        Assert.False( canceled.IsCompleted );
        progress.CancelAll();
        Assert.True( canceled.IsCompletedSuccessfully && cancels == 1 );
    }

    // #647 and #432. Installed templates have stable IDs independent of the user's saved definitions.
    [ AvaloniaFact( DisplayName = "Workspace templates require a unique ID and an installed base" ) ]
    public void TemplateIdentity()
    {
        CustomWorkspace desk = new( "desk", "Desk", WorkspaceKind.Edit, [ StudioRibbonTab.Home ], [], nameof( StudioRibbonTab.Home ), [], EditingArrangement.Editing, WorkspaceLayoutKind.Edit, null );
        Assert.True( WorkspaceLibrary.Templates( [ desk ], _ => false ).IsEmpty );
        var other = desk with
        {
            Id = "alternate"
        };
        Assert.True( WorkspaceLibrary.Templates( [ desk, other ], _ => true ) is [ { Id: "alternate" }, { Id: "desk" } ] );
        try
        {
            _ = WorkspaceLibrary.Templates( [ desk, desk ], _ => true );
            Assert.Fail( "Duplicate workspace template was accepted" );
        }
        catch ( InvalidDataException error )
        {
            Assert.Contains( desk.Id, error.Message, StringComparison.Ordinal );
        }
    }

    // #647 and #412. Prior to this extraction fdbeb901 accepted undefined tabs in both lists.
    [ AvaloniaFact( DisplayName = "Composition rejects unknown tabs, invalid arrangements and duplicate or missing layouts" ) ]
    public void InvalidLayouts()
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
        // #467: a workspace names the panes it opens with, and a mistyped name must not pass unnoticed.
        Reject( EditLayout with
        {
            Panes = [ "notes", "indx" ]
        } );
        Reject( CompareLayout );
        Reject( null );
        return;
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

            Assert.Fail();
        }
    }

    // #671: a declared start layout must exist. The default Full checks above still require Edit and Compare.
    [ AvaloniaFact( DisplayName = "An edition cannot start in an omitted workspace" ) ]
    public void MissingWorkspace()
    {
        var error = Assert.Throws<InvalidOperationException>( () => new WorkspaceRegistry( [ EditLayout, CompareLayout ], kind => kind.ToString(), WorkspaceKind.Reading ) );
        Assert.Equal( nameof( WorkspaceKind.Reading ), error.Message );
    }

    // #646, #647 and #471. The picker filters installed workspaces while the router retains all twelve stable IDs.
    [ AvaloniaFact( DisplayName = "A minimal edition retains the stored workspace and responds only to exact commands" ) ]
    public async Task MinimalEdition()
    {
        WorkspaceRegistry layouts = new( [ CompareLayout, EditLayout ], kind => kind.ToString() );
        Assert.True( layouts.Choices.Select( entry => entry.Kind ).SequenceEqual( [ WorkspaceKind.Edit, WorkspaceKind.Compare ] ) );
        WorkspaceState state = new()
        {
            Workspace = WorkspaceKind.Print,
            Mode = WorkMode.Edit
        };
        Assert.True( layouts.Current( state ) == EditLayout && state.Workspace == WorkspaceKind.Print );
        var session = new EditingSession();
        using var scope = new SessionScope<EditingSession>( Factory, session );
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
        Assert.True( WorkspaceRegistry.Definitions.Select( item => item.Kind ).SequenceEqual( Enum.GetValues<WorkspaceKind>() ) );
        foreach ( var ( kind, id, _ ) in WorkspaceRegistry.Definitions )
        {
            Assert.True( id == "workspace-" + kind.ToString().ToLowerInvariant() && router.HasHandler( id ) );
        }

        Assert.False( router.HasHandler( "workspace-unknown" ) );
        Assert.Equal( "sr OpenABookSourceBeforeUsingOrSavingA", await router.ExecuteAsync( "workspace-compare" ) );
        session.SetBook( BookSide.Original, await BookAsync() );
        Assert.Equal( "sr OpenARevisionEPUBFirst", await router.ExecuteAsync( "workspace-edit" ) );
        Assert.True( await router.ExecuteAsync( "workspace-compare" ) is null );
        session.SetBook( BookSide.Revision, await BookAsync() );
        Assert.Equal( "sr WorkspaceNotIncluded", await router.ExecuteAsync( "workspace-print" ) );
        Assert.True( await router.ExecuteAsync( "workspace-edit" ) is null && opened is [ WorkspaceKind.Compare, WorkspaceKind.Edit ] );
    }

    // #648 and #647. Selecting the missing Original during Compare is valid. A replaced revision or disposed view is not.
    [ AvaloniaFact( DisplayName = "Only the initiating view can store its surface after choosing a comparison source" ) ]
    public async Task InitiatingSurface()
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
        using var first = new SessionScope<EditingSession>( Factory, session );
        using var second = new SessionScope<EditingSession>( Factory, session );
        var expired = first.Find<ShellSession>()!.Prepare( CompareLayout )!;
        var view = second.Find<ShellSession>()!;
        var old = view.Prepare( CompareLayout )!;
        first.Dispose();
        Assert.True( !expired.TryEnter( WorkspaceKind.Edit, new(), out _ ) && old.IsCurrent );
        session.SetBook( BookSide.Revision, await BookAsync() );
        Assert.True( !old.TryEnter( WorkspaceKind.Edit, new(), out _ ) && !state.Surfaces.ContainsKey( WorkspaceKind.Edit ) );
        var superseded = view.Prepare( CompareLayout )!;
        state.Workspace = WorkspaceKind.Print;
        second.OnChanged();
        Assert.True( !superseded.TryEnter( WorkspaceKind.Edit, new(), out _ ) && state.ActiveWorkspace == WorkspaceKind.Print );
        state.Workspace = WorkspaceKind.Edit;
        Assert.False( superseded.IsCurrent );
        var earlier = view.Prepare( CompareLayout )!;
        var change = view.Prepare( CompareLayout )!;
        Assert.False( earlier.TryEnter( WorkspaceKind.Edit, new(), out _ ) );
        session.SetBook( BookSide.Original, await BookAsync() );
        second.OnChanged();
        WorkspaceSurfaceState outgoing = new()
        {
            RibbonTab = StudioRibbonTab.Insert
        };
        var version = session.ChangeVersion;
        Assert.True( change.TryEnter( WorkspaceKind.Edit, outgoing, out var saved ) && ReferenceEquals( comparison, saved ) );
        Assert.True( state.ActiveWorkspace == WorkspaceKind.Compare && change.IsCurrent );
        Assert.True( !change.TryEnter( WorkspaceKind.Edit, new(), out _ ) && ReferenceEquals( outgoing, state.Surfaces[ WorkspaceKind.Edit ] ) );
        Assert.True( session.ChangeVersion == version && !session.CanUndo );
        second.Dispose();
        Assert.True( !change.IsCurrent && view.Prepare( EditLayout ) is null );
    }

    // #651. Every window uses the same preferences while a project can change during a dialog.
    [ AvaloniaFact( DisplayName = "An older layout dialog cannot save another project or undo a second window's save" ) ]
    public async Task StaleLayoutDialog()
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
            Assert.True( await saving is null && library.Read().IsEmpty );
            TaskCompletionSource<ImmutableArray<NamedWorkspaceLayout>?> changes = new( TaskCreationOptions.RunContinuationsAsynchronously );
            var editing = library.ManageAsync( _ => changes.Task );
            Assert.True( await library.SaveAsAsync( _ => Task.FromResult<string?>( "Second window" ), () => new() ) is not null );
            changes.SetResult( [] );
            Assert.True( await editing == ShellText.LayoutCouldNotBeStored );
            Assert.True( library.Read() is [ { Name: "Second window" } ] );
        }
        finally
        {
            folder.Delete( true );
        }
    }

    // #651. A layout can finish after its window has already opened a different project.
    [ AvaloniaFact( DisplayName = "A named layout cannot replace the status or slots of a later session" ) ]
    public async Task StaleNamedLayout()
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
            () =>
        {
        },
            kind => kind.ToString(),
            key => key );
        var loading = layouts.ApplyNamedAsync( new()
        {
            Name = "reader",
            Kind = WorkspaceLayoutKind.Edit
        } );
        Assert.False( loading.IsCompleted );
        host.Session = new();
        pending.SetResult();
        Assert.True( await loading is null && host.Session.Workspace.LayoutPresets.Count == 0 );
    }

    // #646 and #357. Saving and resetting are separate operations, even in a revision-only session.
    [ AvaloniaFact( DisplayName = "A saved preset survives reset and mode shortcuts restore the complete source arrangement" ) ]
    public async Task PresetReset()
    {
        EditingSession session = new();
        using var scope = new SessionScope<EditingSession>( Factory, session );
        LayoutCommands commands = new( scope.Find<ShellSession>, key => key );
        List<string> applied = [];
        CommandRegistry<ICommandDeclaration> router = new( () => null, () => [] );
        commands.Register( router, Arrange, () => Task.FromResult( true ), Enter );
        Assert.Equal( "OpenARevisionEPUBFirst", await router.ExecuteAsync( "mode-edit" ) );
        Assert.Equal( "OpenARevisionEPUBForTheEditLayout", await router.ExecuteAsync( "layout-edit" ) );
        foreach ( var command in new[] { "layout-compare", "layout-save" } )
        {
            Assert.Equal( "OpenABookSourceBeforeUsingOrSavingA", await router.ExecuteAsync( command ) );
        }
        Assert.True( applied.Count == 0 && !router.HasHandler( "layout-edit-other" ) );
        session.SetBook( BookSide.Revision, await BookAsync() );
        Assert.Equal( "OpenOriginalRevisionAndPDFSourcesForThePDF", await router.ExecuteAsync( "layout-pdf" ) );
        foreach ( var id in new[] { "layout-edit", "layout-compare", "layout-save", "layout-reset" }

        )
        {
            Assert.True( await router.ExecuteAsync( id ) is null && applied.Last() == id );
        }

        var state = session.Workspace;
        var version = session.ChangeVersion;
        var preset = WorkspaceLayouts.Default( WorkspaceLayoutKind.Edit );
        preset.NavigatorPinned = !preset.NavigatorPinned;
        LayoutCommands.Store( session, WorkspaceLayoutKind.Edit, preset );
        var reset = LayoutCommands.Select( state, WorkspaceLayoutKind.Edit, true );
        var saved = LayoutCommands.Select( state, WorkspaceLayoutKind.Edit, false );
        Assert.True( !reset.Saved && saved.Saved && saved.Preset.NavigatorPinned != reset.Preset.NavigatorPinned );
        Assert.True( session.ChangeVersion == version + 1 && ReferenceEquals( state.LayoutPresets[ WorkspaceLayoutKind.Edit ], preset ) );
        state.OriginalReferenceHidden = true;
        Assert.True( await router.ExecuteAsync( "three-way" ) is null && state is { ThreeWay: true, OriginalReferenceHidden: false } );
        state.OriginalReferenceHidden = true;
        Assert.True( await router.ExecuteAsync( "two-way" ) is null && state is { ThreeWay: false, OriginalReferenceHidden: false } );
        Assert.True( state.Mode == WorkMode.Compare && await router.ExecuteAsync( "mode-edit" ) is null && state.Mode == WorkMode.Edit );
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
    }

    // #646 and #648. A picker for a retired project must not change the next project's mode or publish a cancellation.
    [ AvaloniaFact( DisplayName = "Starting comparison ignores a replacement revision or view but accepts the requested original" ) ]
    public async Task ComparisonStart()
    {
        EditingSession session = new();
        session.SetBook( BookSide.Revision, await BookAsync() );
        using var first = new SessionScope<EditingSession>( Factory, session );
        using var second = new SessionScope<EditingSession>( Factory, session );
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
        Assert.False( pending.IsCompleted );
        session.SetBook( BookSide.Revision, await BookAsync() );
        choice.SetResult();
        Assert.True( await pending is null && entered.Count == 0 && cancelled == 0 );
        Assert.True( await router.ExecuteAsync( "mode-compare" ) is null && cancelled == 1 );
        choice = new( TaskCreationOptions.RunContinuationsAsynchronously );
        pending = router.ExecuteAsync( "mode-compare" );
        view = second.Find<ShellSession>()!;
        first.Dispose();
        choice.SetResult();
        Assert.True( await pending is null && entered.Count == 0 && cancelled == 1 );
        choice = new( TaskCreationOptions.RunContinuationsAsynchronously );
        pending = router.ExecuteAsync( "mode-compare" );
        session.SetBook( BookSide.Original, await BookAsync() );
        choice.SetResult();
        Assert.True( await pending is null && entered.SequenceEqual( [ WorkMode.Compare ] ) );
        Assert.True( await view.ComparisonReadyAsync( () => throw new InvalidOperationException(), () => cancelled ++ ) );
        Assert.Equal( 1, cancelled );
    }

    // #646 and #651. A pane omitted from the edition has neither a docking handler nor a palette entry.
    [ AvaloniaFact( DisplayName = "All dock actions use the same installed pane and handler as the palette" ) ]
    public async Task InstalledDockActions()
    {
        CommandRouter router = new( () => null, () => [] );
        List<string> actions = [];
        DockCommands.Register( router, pane => pane == "history", ( action, pane ) =>
        {
            actions.Add( action + ":" + pane );
            return Task.CompletedTask;
        }, () => null );
        var entries = DockCommands.Definitions( [ "history" ], pane => pane, "Panels" ).ToArray();
        Assert.True( entries.Length == DockAction.All.Length && entries.All( entry => router.HasHandler( entry.Id ) ) );
        Assert.True( !router.HasHandler( "tool:hide:issues" ) && router.HasHandler( "tool:show:book" ) );
        Assert.True( await router.ExecuteAsync( "tool:hide:history" ) is null );
        Assert.True( actions is [ "hide:history" ] );
    }

    // #647 and #651. A Reading composition contributes only its own panels to the palette.
    [ AvaloniaFact( DisplayName = "Panel aliases, unavailable controls and direct toggles share one pane identity" ) ]
    public async Task PanelAliases()
    {
        var toggles = new PanelToggles( [ "history", "bookmarks", "annotations" ] );
        var aliases = toggles.Aliases( pane => pane, "View" ).Select( command => command.Id );
        Assert.True( aliases.SequenceEqual( [ "panel-history", "panel-bookmarks", "panel-annotations" ] ) );
        // #647, #662. Saved Full aliases stay unavailable in Reading, including the dashboard.
        Assert.True( toggles.Absent.IsSupersetOf( [ "panel-automation", "panel-publication", "panel-source", "show-notes" ] ) );
        Assert.True( toggles.Absent.Contains( "panel-issues" ) && toggles.Absent.Contains( "layout-proofreading" ) );
        Assert.True( toggles.Absent.Contains( "toggle-panel:issues" ) && !toggles.Absent.Contains( "toggle-panel:history" ) );
        CommandRouter router = new( () => null, () => [] );
        List<string> selected = [];
        PanelToggles.Register( router, pane =>
        {
            selected.Add( pane );
            return Task.CompletedTask;
        }, pane => pane == "issues" ? "absent" : null );
        Assert.True( await router.ExecuteAsync( "panel-history" ) is null );
        Assert.True( await router.ExecuteAsync( "toggle-panel:history" ) is null );
        Assert.Equal( "absent", await router.ExecuteAsync( "panel-issues" ) );
        Assert.True( selected is [ "history", "history" ] );
    }

    // #647 and #632. Only IDs supplied by installed modules receive exact toggle and docking commands.
    [ AvaloniaFact( DisplayName = "A contributed pane can be shown and docked without an open command prefix" ) ]
    public async Task ContributedPane()
    {
        CommandRouter router = new( () => null, () => [] );
        const string pane = "module-glossary";
        string? selected = null;
        PanelToggles.Register( router, Select, _ => null, [ pane ] );
        DockCommands.Register( router, [ pane ], ( action, id ) => Select( action + ":" + id ), () => null );
        Assert.True( await router.ExecuteAsync( "toggle-panel:module-glossary" ) is null && selected == pane );
        Assert.True( await router.ExecuteAsync( "tool:hide:module-glossary" ) is null && selected == "hide:" + pane );
        Assert.True( !router.HasHandler( "toggle-panel:module-other" ) && !router.HasHandler( "tool:hide:module-other" ) );
        return;
        Task Select( string id )
        {
            selected = id;
            return Task.CompletedTask;
        }
    }

    // #646 and #632 (31a8580e). A pane name needs an explicit focus command in one of the two original groups.
    [ AvaloniaFact( DisplayName = "Focus dispatch awaits exactly the seven default panes and ignores hidden panels" ) ]
    public async Task FocusDispatch()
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
        Assert.True( navigation is [ { Id: "focus-changes" }, { Id: "focus-book" } ] );
        Assert.True( tools.Select( item => item.Id ).SequenceEqual( [ "focus-inspector", "focus-correction", "focus-validation", "focus-find", "focus-pdf-alignment" ] ) );
        Assert.True( tools.Single( item => item.Key is not null ) is { Id: "focus-find", Key: ConsoleKey.F, ExplorerOnly: false } );
        foreach ( var ( pane, _ ) in WorkspaceDockingState.AdditionalPanes )
        {
            Assert.False( router.HasHandler( "focus-" + pane ) );
        }

        foreach ( var item in navigation.Concat( tools ) )
        {
            Assert.False( router.HasHandler( item.Id + "-extra" ) );
            var pending = router.ExecuteAsync( item.Id );
            if ( selected.Count == 1 )
            {
                Assert.False( pending.IsCompleted );
                ready.SetResult();
            }

            Assert.True( await pending is null );
        }

        Assert.True( selected is [ WorkspaceDockingState.ChangesPane, WorkspaceDockingState.BookPane, WorkspaceDockingState.InspectorPane, WorkspaceDockingState.CorrectionPane, WorkspaceDockingState.ValidationPane, WorkspaceDockingState.FindPane, WorkspaceDockingState.PdfAlignmentPane ] );
    }

    // #646 and #648. Automatic layout clears manual pins in the current workspace before reflow.
    [ AvaloniaFact( DisplayName = "Panel layout reads current columns and resets only the active view's preferences" ) ]
    public async Task PanelLayout()
    {
        var session = new EditingSession();
        var state = session.Workspace;
        state.NavigatorPinned = true;
        state.InspectorPinned = true;
        state.InspectorHidden = true;
        state.RibbonCollapsed = true;
        using var scope = new SessionScope<EditingSession>( Factory, session );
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
                () => operations.Add( "maximize" ),
                operations.Add ) );
        Assert.True( PanelLayoutCommands.Outline.Single() is { Key: ConsoleKey.F5, ExplorerOnly: true } );
        Assert.True( PanelLayoutCommands.Ribbon.Single() is { Key: ConsoleKey.F1, ExplorerOnly: false } );
        foreach ( var item in PanelLayoutCommands.Columns )
        {
            Assert.Equal( "sr ShowAtLeastTwoSourceColumnsFirst", await router.ExecuteAsync( item.Id ) );
        }

        Assert.Empty( operations );
        columns = true;
        string[] layoutChanges = [ "balance-source-columns", "focus-source-divider", "tool-docking", "auto-panels" ];
        foreach ( var id in layoutChanges )
        {
            Assert.True( await router.ExecuteAsync( id ) is null, id );
        }

        Assert.True( state.RibbonCollapsed
            && operations is [ "balance", "divider", "dock", "apply", "sr AutomaticPanelLayoutRestoredUsePanelsOrSearchCommands" ] );
        Assert.True( await router.ExecuteAsync( "collapse-ribbon" ) is null && !state.RibbonCollapsed );
        Assert.True( await router.ExecuteAsync( "refresh-outline" ) is null );
        Assert.True( operations is [ .., "refresh", "sr BookOutlineRefreshedFromCurrentDrafts" ] );
        Assert.True( await router.ExecuteAsync( PanelLayoutCommands.Editor.Single().Id ) is null && operations is [ .., "maximize" ] );
        var pending = router.ExecuteAsync( "hide-inspector" );
        Assert.False( pending.IsCompleted );
        hiding.SetResult();
        Assert.True( await pending is null );
        scope.Dispose();
        Assert.True( await router.ExecuteAsync( "collapse-ribbon" ) == "sr WorkspaceNotIncluded" && !state.RibbonCollapsed );
        return;
        void Apply()
        {
            Assert.True( state is { NavigatorPinned: false, InspectorPinned: false, InspectorHidden: false } );
            operations.Add( "apply" );
        }
    }

    // #646 and #651. The project menu must not save a replacement session or revert a new path after a picker.
    [ AvaloniaFact( DisplayName = "Project menu choices belong to the current session and saved path" ) ]
    public async Task ProjectChoices()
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
                _ => Done(),
                name =>
        {
            reads.Add( name );
            return Task.CompletedTask;
        },
                () => null,
                _ => Done(),
                "PDF",
                () => null ) );
        Assert.True( ProjectLifecycleCommands.Definitions.All( entry => router.HasHandler( entry.Id ) ) );
        var save = router.ExecuteAsync( "save-project-as" );
        active = new();
        destination.SetResult( "second" );
        Assert.True( await save is null && writes.Count == 0 );
        var revert = router.ExecuteAsync( "revert-project" );
        path = "third";
        confirmation.SetResult( true );
        Assert.True( await revert is null && reads.Count == 0 );
        Assert.True( await router.ExecuteAsync( "revert-project" ) is null && reads is [ "third" ] );
    }

    // #317, #648 and #651. A newer draft can replace a pending one without changing the count in the prompt.
    [ AvaloniaFact( DisplayName = "Removing the revision requires fresh confirmation after a draft changes" ) ]
    public async Task RevisionRemoval()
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
        Assert.True( result is null && captures == 0 && shown.Count == 0 );
        Assert.True( session.Project.After == book && draft is { Draft: "<second", Modified: true } );
        result = await sources.RemoveAsync( BookSide.Revision, ( _, _ ) => Task.FromResult( ConfirmationChoice.Discard ) );
        Assert.True( result is not null && captures == 1 && shown is [ BookSide.Revision ] );
        Assert.True( session.Project.After is null && !session.HasDrafts );
    }

    // #646, fdbeb901 and the Apply/Save/Export contract. All writers share the busy gate, including dictionary export.
    [ AvaloniaFact( DisplayName = "File commands cannot overlap dictionary writes and return to the same valid draft" ) ]
    public async Task DictionaryWriteExclusion()
    {
        var session = new EditingSession();
        var ( draft, pending ) = await AddPendingDraftAsync( session );
        Assert.True( draft is { Modified: true, Error: null } );
        // #651 and #671. File operations must explain a busy project even when the App catalog is absent.
        Assert.True( new FileCommandRules().Unavailable( FileCommandRules.Save, FileWrite.Project, session, new() ) == ShellText.WaitForTheProjectSaveToFinish );
        FileCommandRules rules = new( key => "sr " + key, ( template, _ ) => template );
        var validation = new ValidationCheck();
        var writes = new FileWriteState();
        string[] commits = [ FileCommandRules.Apply, FileCommandRules.Save, FileCommandRules.Export ];
        foreach ( var kind in Enum.GetValues<FileWrite>() )
        {
            TaskCompletionSource finish = new();
            var write = writes.Begin( kind, () => finish.Task );
            Assert.True( writes.InProgress && writes.Active == kind && !write.IsCompleted );
            foreach ( var id in commits )
            {
                var refusal = rules.Unavailable( id, writes.Active, session, validation );
                Assert.True( refusal is not null );
                if ( kind == FileWrite.ProofingDictionary )
                {
                    Assert.Equal( "sr WaitForTheCurrentFileWriteToFinish", refusal );
                }
            }

            finish.SetResult();
            await write;
            writes.End();
            foreach ( var id in commits )
            {
                Assert.True( rules.Unavailable( id, writes.Active, session, validation ) is null, id );
            }
        }

        Assert.True( draft.Draft == pending && draft.Modified && writes is { InProgress: false, Pending: null } );
    }

    // #646, #648 and #471. Resolve the side at dispatch, keep the pending picker and surface the first blocking draft.
    [ AvaloniaFact( DisplayName = "Opening and removing book sources uses exact sides and export follows live validation" ) ]
    public async Task BookSources()
    {
        var session = new EditingSession();
        using var scope = new SessionScope<EditingSession>( Factory, session );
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
                () => Track( "export-xhtml" ),
                () => Track( "ready" ),
                Track,
                calls.Add ) );
        Assert.True( ProjectFileCommands.Shortcut( "open-revision" ) == ConsoleKey.O && ProjectFileCommands.Shortcut( "save" ) == ConsoleKey.S );
        Assert.True( !router.HasHandler( "open-pdf-more" ) && ProjectFileCommands.Shortcut( "save-as" ) is null );
        Assert.Equal( "NoBookSelected", await router.ExecuteAsync( "remove-original-source" ) );
        Assert.Equal( "OpenABookOrSourcePDFBeforeSavingA", await router.ExecuteAsync( "save" ) );
        // #681. Shell supplies the write refusal. The Findings suite covers the three format bindings.
        Assert.True( !router.HasHandler( "report-html" )
            && rules.ReportUnavailable( writes.Active, validation ) == "OpenARevisionAndRunValidationBeforeExportingIts" );
        var opening = router.ExecuteAsync( "open-original" );
        Assert.True( !opening.IsCompleted && calls is [ "open Original" ] );
        picker.SetResult();
        Assert.True( await opening is null );
        session.SetBook( BookSide.Original, await BookAsync() );
        session.SetBook( BookSide.Revision, await BookAsync() );
        string[] available = [ "open-revision", "open-pdf", "open-project", "save", "export", "publication-readiness", "remove-revision-source", "remove-original-source" ];
        foreach ( var id in available )
        {
            Assert.True( await router.ExecuteAsync( id ) is null, id );
        }

        Assert.True( calls is [ "open Original", "open Revision", "pdf", "project", "save", "export", "ready", "remove Revision", "remove Original" ] );
        var draft = session.Open( BookSide.Revision, "first.xhtml" );
        session.UpdateDraft( draft, "<html" );
        var block = await router.ExecuteAsync( "export" );
        Assert.Equal( "FixOrDiscardTheInvalidDraftInBefore first.xhtml BeforeExportingFragment", block );
        Assert.True( await router.ExecuteAsync( "show-blocking-error" ) is null );
        Assert.True( calls[ ^ 1 ] == "FixOrDiscardTheInvalidDraftInBefore first.xhtml BeforeSavingFragment" && draft.Draft == "<html" );
        return;
        Task Track( string call )
        {
            calls.Add( call );
            return picker.Task;
        }
    }

    // #646 and TD-84. A previous book path can survive PDF focus. Refuse discard without losing its valid or broken draft.
    [ AvaloniaFact( DisplayName = "Discard only targets a writable active book and waits for the refresh after a successful reset" ) ]
    public async Task DiscardDraft()
    {
        var session = new EditingSession();
        session.SetBook( BookSide.Revision, await BookAsync() );
        using var scope = new SessionScope<EditingSession>( Factory, session );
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
        Assert.Equal( "sr TheActiveResourceHasNoDraftToDiscard", await router.ExecuteAsync( discard ) );
        pdf = false;
        await writes.Begin( FileWrite.ProofingDictionary, Done );
        Assert.Equal( "sr WaitForTheCurrentFileWriteToFinish", await router.ExecuteAsync( discard ) );
        Assert.True( buffer is { Draft: "<html", Modified: true } );
        writes.End();
        var pending = router.ExecuteAsync( discard );
        Assert.True( !pending.IsCompleted && !buffer.Modified && buffer.Draft == original );
        refresh.SetResult();
        Assert.True( await pending is null && router.Unavailable( discard ) is not null );
        scope.Dispose();
        Assert.Equal( "sr WorkspaceNotIncluded", await router.ExecuteAsync( "undo" ) );
    }

    // #646, #471 and #632. The session group uses exact keys and keeps Apply All independent of the current selection.
    [ AvaloniaFact( DisplayName = "Draft history and pending changes follow live state with distinct shortcuts and selection scope" ) ]
    public async Task LiveHistory()
    {
        var session = new EditingSession();
        using var scope = new SessionScope<EditingSession>( Factory, session );
        var drafts = Commands( scope, new(), () => false );
        CommandRegistry<ICommandDeclaration> router = new( () => null, () => [] );
        List<string> calls = [];
        drafts.Register( router,
            new( () => Call( "open" ), () => Call( "selected" ), () => Call( "all" ), Done, redo => Call( redo ? "redo" : "undo" ) ) );
        Assert.True( DraftCommands.Shortcut( "undo" ) == ( ConsoleKey.Z, false ) && DraftCommands.Shortcut( "redo" ) == ( ConsoleKey.Z, true ) );
        Assert.True( DraftCommands.Shortcut( "apply-drafts" ) == ( ConsoleKey.Enter, false ) && !router.HasHandler( "apply-drafts-more" ) );
        Assert.Equal( "sr OpenARevisionEPUBFirst", await router.ExecuteAsync( "drafts" ) );
        session.SetBook( BookSide.Revision, await BookAsync() );
        Assert.True( await router.ExecuteAsync( "drafts" ) is null );
        Assert.Equal( "sr NoPendingDrafts", await router.ExecuteAsync( "apply-selected-drafts" ) );
        var draft = session.Open( BookSide.Revision, "first.xhtml" );
        session.UpdateDraft( draft, draft.Draft + "\n" );
        // #651 and #654. Both editor menus must stop addressing a draft when the workspace is replaced.
        Assert.Equal( HistoryScope.Draft, HistoryControls.MenuStep( session, draft, false ).Scope );
        Assert.False( HistoryControls.MenuStep( new EditingSession(), draft, false ).CanStep );
        Assert.True( await router.ExecuteAsync( "apply-selected-drafts" ) is null );
        Assert.True( await router.ExecuteAsync( "apply-drafts" ) is null );
        Assert.True( await router.ExecuteAsync( "undo" ) is null );
        await session.StepHistoryAsync( draft, false, ct: TestContext.Current.CancellationToken );
        Assert.True( await router.ExecuteAsync( "redo" ) is null );
        Assert.True( calls is [ "open", "selected", "all", "undo", "redo" ] );
        return;
        Task Call( string action )
        {
            calls.Add( action );
            return Done();
        }
    }

    private static DraftCommands Commands( SessionScope<EditingSession> scope, FileWriteState writes, Func<bool> pdfFocused ) => new( scope.Find<ShellSession>,
        writes,
        () => new(),
        new( Translate, ( template, _ ) => template ),
        session => DraftCommands.ActiveDraft( session, pdfFocused() ),
        () => null,
        Translate );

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
