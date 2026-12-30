using Avalonia.Automation;
using Avalonia.LogicalTree;
using Vipl.BookProof.Core.Localization;
using Vipl.BookProof.Ribbon;

namespace Vipl.BookProof.App.Tests;

public sealed partial class ShellChecks
{
    // #709. At compact widths Edit and Print place regular task tabs under More tabs.
    // Invoke the actual menu item, then widen the window and check that the same page stays selected.
    // The menu must also show the item: it stayed empty on the screen while its list of items was correct.
    [ AvaloniaTheory( DisplayName = "More tabs reveals a compact task page and keeps it selected after resizing" ) ]
    [ InlineData( "workspace-edit", StudioRibbonTab.Proofing ) ]
    [ InlineData( "workspace-print", StudioRibbonTab.PrintOutput ) ]
    public void CompactTaskTabs( string workspace, StudioRibbonTab page )
    {
        var studio = OpenDemoDesign();
        Execute( studio, workspace );
        ResizeStudio( studio, 480 );
        Settle( studio );
        var target = RibbonTab( studio, page );
        Assert.False( target.IsVisible );
        var more = OpenMoreTabs( studio );
        var item = Assert.Single( more.Items.OfType<MenuItem>(), row => Equals( row.Header, target.Header ) );
        Assert.True( item is { IsEnabled: true, IsEffectivelyVisible: true, Bounds.Height: > 0 } );
        item.RaiseEvent( new RoutedEventArgs( MenuItem.ClickEvent ) );
        more.Hide();
        CheckSelection();
        ResizeStudio( studio, 1440 );
        CheckSelection();
        Execute( studio, "workspace-reading" );
        Assert.False( target.IsVisible );
        return;

        void CheckSelection()
        {
            Settle( studio );
            Assert.Same( target, studio.Ribbon.SelectedItem );
            Assert.True( target.IsEffectivelyVisible );
        }
    }

    private static MenuFlyout OpenMoreTabs( StudioWindow studio )
    {
        var button = studio.GetVisualDescendants().OfType<Button>().Single( control => AutomationProperties.GetName( control ) == ControlsText.MoreTabs );
        Assert.True( button is { IsEffectivelyVisible: true, IsEnabled: true } );
        var more = Assert.IsType<MenuFlyout>( button.Flyout );
        more.ShowAt( button );
        Dispatcher.UIThread.RunJobs();
        return more;
    }

    // #649: host the same dialog in the shared view adapter and retain the original interaction and layout checks.
    [ AvaloniaFact( DisplayName = "A workspace is exported and imported as a whole, kept with the preferences, opened from the picker without touching drafts, and a collision, a cancelled choice or a bad file changes nothing it should not" ) ]
    public void CustomWorkspaceWorkflow()
    {
        var ( studio, booksPreserved, store, draft ) = OpenWithoutPreference( "workspaces.json" );

        // #432 and #647: export writes the open built-in workspace with the arrangement it has now; nothing in the project changes.
        Execute( studio, "workspace-review" );
        var file = Path.Combine( TempDirectory, "review-desk.bpworkspace" );
        var suggested = ExportTo( studio, "workspace-export", file );
        var exported = CustomWorkspaceFile.Parse( File.ReadAllText( file ), _ => true ).Workspace;
        Assert.True( suggested == FilePatterns.WorkspaceFileName( UiText.WorkspaceReviewTitle ) + "|" + FilePatterns.WorkspacePattern && exported is { Base: WorkspaceKind.Review, Layout: WorkspaceLayoutKind.Edit, Preset: not null } && exported.Preset.InspectorHidden == studio.State.InspectorHidden
            && exported.Name == UiText.WorkspaceReviewTitle && exported.Tabs.SequenceEqual( [ StudioRibbonTab.Home, StudioRibbonTab.Proofing, StudioRibbonTab.Validation, StudioRibbonTab.Format, StudioRibbonTab.View ] )
            && studio.GlobalStatus.Text == UiText.Format( ShellText.WorkspaceExported, exported.Name, "review-desk.bpworkspace" ) && Kept().Length == 0 && Untouched(),
            "The open workspace was not exported as it is: " + studio.GlobalStatus.Text );

        // A definition with its own tab over a hidden source tab and a command unknown here is imported whole.
        // Review shows Home since the shared header of #709, so the definition itself leaves it out.
        exported.Preset!.InspectorHidden = true;
        var desk = exported with
        {
            Id = "desk-1",
            Name = "Proofing desk",
            Tabs = exported.Tabs.Remove( StudioRibbonTab.Home ),
            InitialTab = "my-tools",
            Ribbons = [ new( "my-tools", "My tools", [ new( "clipboard", "Clipboard", [ new( "paste", RibbonCommandSize.Large ), new( "future-command", RibbonCommandSize.Icon ) ] ) ] ) ]
        };
        File.WriteAllText( file, CustomWorkspaceFile.Serialize( desk ) );
        studio.Files.Pick = ( _, patterns ) => Task.FromResult( patterns.Contains( FilePatterns.WorkspacePattern ) ? file : null );
        Execute( studio, "workspace-import" );
        Assert.True( Kept().SequenceEqual( [ "Proofing desk" ] ) && File.Exists( store )
            && studio.GlobalStatus.Text == UiText.Format( ShellText.WorkspaceImportedUnresolved, "Proofing desk", 1, "future-command" ) && Untouched(),
            "The workspace was not imported with its unresolved command named: " + studio.GlobalStatus.Text );
        Assert.True( PickerRows().SequenceEqual( [ UiText.Format( ControlsText.TwoPartDetail, "Proofing desk", UiText.WorkspaceReviewTitle ) ] ), "The picker does not list the kept workspace: " + string.Join( ", ", PickerRows() ) );

        // Opening it from another workspace restores its built-in workspace and arrangement; the draft and books stay.
        Execute( studio, "workspace-edit", "layout-reset" );
        Assert.True( studio.State is { ActiveWorkspace: WorkspaceKind.Edit, InspectorHidden: false }, "The Edit workspace did not open with its Inspector" );
        Execute( studio, "workspace-custom:desk-1" );
        Assert.True( studio.State is { ActiveWorkspace: WorkspaceKind.Review, InspectorHidden: true }
               && studio.GlobalStatus.Text == UiText.Format( ShellText.CustomWorkspaceOpenedUnresolved, "Proofing desk", 1 ) && Untouched(),
            "The kept workspace was not opened over its built-in one: " + studio.GlobalStatus.Text );

        // Its own tab is drawn by the ribbon's command controls: Paste is the registered command although Home is hidden.
        studio.UpdateLayout();
        var own = studio.Ribbon.Items.OfType<TabItem>().Single( tab => tab.Tag as string == "my-tools" );
        var placed = own.GetLogicalDescendants().OfType<Button>().ToArray();
        var paste = placed.Single( button => button.Tag as string == "paste" );
        Assert.True( ReferenceEquals( studio.Ribbon.SelectedItem, own ) && own.Header as string == "My tools" && Tabs().All( tab => tab.Tag is not StudioRibbonTab.Home )
            && Tabs().Count( tab => tab.Tag is StudioRibbonTab.Proofing or StudioRibbonTab.View ) == 2,
            "The header does not show the workspace's own tab beside only the built-in tabs it names: " + string.Join( ", ", Tabs().Select( tab => tab.Header ) ) );
        Assert.True( paste.Classes.Contains( "studio-ribbon-large" ) && studio.Commands[ "paste" ].Contains( paste ) && paste.IsEnabled == studio.CommandUnavailable( "paste" ) is null
            && placed.Single( button => button.Classes.Contains( "studio-unresolved-command" ) ) is { IsEnabled: false } missing
            && ToolTip.GetTip( missing ) as string == UiText.Format( ShellText.UnresolvedWorkspaceCommand, "future-command" ),
            "The placed commands are not the ribbon's own controls, or the unknown command is not shown disabled" );
        // The views of the documents are built again while the tab stays, and its commands go on following their state.
        Execute( studio, "view-code" );
        Assert.True( studio.Commands[ "paste" ].Contains( paste ), "The placed command was forgotten together with the former views" );
        Assert.True( studio.GetVisualDescendants().OfType<Button>().Single( button => button.Classes.Contains( "studio-layout-picker" ) ).GetVisualDescendants().OfType<TextBlock>().Any( text => text.Text == "Proofing desk" ),
            "The picker does not name the open custom workspace" );
        SaveCapture( studio, "custom-workspace-ribbon.png" );

        // Exporting the open custom workspace keeps its own tab and the unknown command exactly.
        var again = Path.Combine( TempDirectory, "desk-again.bpworkspace" );
        studio.Files.SavePath = ( _, _ ) => Task.FromResult<string?>( again );
        Execute( studio, "workspace-export" );
        var round = CustomWorkspaceFile.Parse( File.ReadAllText( again ), _ => true ).Workspace;
        Assert.True( round is { Id: "desk-1", Name: "Proofing desk", InitialTab: "my-tools" } && CustomWorkspaces.PlacedCommands( round ).SequenceEqual( [ "paste", "future-command" ] )
            && round.Ribbons[ 0 ].Groups[ 0 ].Commands[ 1 ].Size == RibbonCommandSize.Icon,
            "The custom tab did not survive opening and exporting" );

        // Leaving the workspace removes its tab and takes its controls out of the command registry.
        Execute( studio, "workspace-edit" );
        Assert.True( !studio.Ribbon.Items.Contains( own ) && !studio.Commands[ "paste" ].Contains( paste ) && Tabs().Any( tab => tab.Tag is StudioRibbonTab.Home ),
            "The custom tab outlived its workspace" );

        // A second window of the same person reads the same preferences, as after a restart.
        var other = OpenRevision( NavigationBook() );
        Assert.True( other.KeptWorkspaceNames().SequenceEqual( [ "Proofing desk" ] ), "Another window does not see the kept workspace" );
        other.CloseTestSession();

        // A collision asks; Cancel keeps the list, Keep both adds a numbered copy, Replace swaps the definition.
        string? collided = null;
        studio.Answers.WorkspaceCollision = name =>
        {
            collided = name;
            return Task.FromResult( ConfirmationChoice.Cancel );
        };
        var before = File.ReadAllText( store );
        Execute( studio, "workspace-import" );
        Assert.True( collided == "Proofing desk" && File.ReadAllText( store ) == before && studio.GlobalStatus.Text == UiText.Format( ShellText.WorkspaceImportCancelled, "review-desk.bpworkspace" ),
            "A cancelled collision changed the kept workspaces: " + studio.GlobalStatus.Text );
        ImportAgain( ConfirmationChoice.Save, [ "Proofing desk", "Proofing desk (2)" ], "Keep both did not add a numbered copy: " );
        ImportAgain( ConfirmationChoice.Replace, [ "Proofing desk (2)", "Proofing desk" ], "Replace did not swap the collided workspace: " );

        // A contradictory or foreign file is refused as a whole with its reason.
        before = File.ReadAllText( store );

        Refused( CustomWorkspaceFile.Serialize( desk ).Replace( "\"initialTab\": \"my-tools\"", "\"initialTab\": \"Home\"", StringComparison.Ordinal ),
            ErrorText.Format( RibbonContractsErrors.WorkspaceInitialTabNotOffered, "Home" ) );
        Refused( "{ not a workspace", RibbonContractsErrors.TheWorkspaceFileCannotBeRead );

        File.Delete( store );
        studio.CloseTestSession();
        return;

        string[] Kept() => [ .. studio.KeptWorkspaceNames() ];

        bool Untouched() => studio.Session.Open( BookSide.Revision, "book.xhtml" ).Draft == draft && booksPreserved();

        string[] PickerRows() => [ .. LayoutPickerRows( studio, "studio-custom-workspace" ).Select( row => ( string ) ToolTip.GetTip( row )! ) ];

        TabItem[] Tabs() => [ .. studio.Ribbon.Items.OfType<TabItem>().Where( tab => tab.IsVisible ) ];

        void ImportAgain( ConfirmationChoice choice, string[] expected, string failure )
        {
            studio.Answers.WorkspaceCollision = _ => Task.FromResult( choice );
            Execute( studio, "workspace-import" );
            Assert.True( Kept().SequenceEqual( expected ), failure + string.Join( ", ", Kept() ) );
        }

        void Refused( string text, string reason )
        {
            File.WriteAllText( file, text );
            Execute( studio, "workspace-import" );
            Assert.True( File.ReadAllText( store ) == before && studio.GlobalStatus.Text == UiText.Format( ShellText.WorkspaceImportRefused, "review-desk.bpworkspace", reason ) && Untouched(),
                "A file that is not a usable workspace changed the kept workspaces: " + studio.GlobalStatus.Text );
        }
    }

    // #646, #632: an imported button with a dynamic prefix but no layout name must stay visible
    // as an unresolved placement. Import, opening and the router must all agree about the missing target.
    [ AvaloniaFact( DisplayName = "Dynamic workspace placement with a missing layout name stays disabled" ) ]
    public void IncompleteWorkspaceCommand()
    {
        const string incomplete = "layout-named:";
        var ( studio, preserved, _, _ ) = OpenWithoutPreference( "workspaces.json" );
        var file = Path.Combine( TempDirectory, "missing-layout.bpworkspace" );
        ExportTo( studio, "workspace-export", file );
        var saved = CustomWorkspaceFile.Parse( File.ReadAllText( file ), _ => true ).Workspace;
        CustomRibbonGroup group = new( "layouts", "Layouts", [ new( incomplete, RibbonCommandSize.Icon ) ] );
        var desk = saved with
        {
            Id = "imported-layout",
            Name = "Imported layout",
            InitialTab = "layouts-tab",
            Ribbons = [ new( "layouts-tab", "My layouts", [ group ] ) ]
        };
        File.WriteAllText( file, CustomWorkspaceFile.Serialize( desk ) );
        studio.Files.Pick = ( _, _ ) => Task.FromResult<string?>( file );
        Execute( studio, "workspace-import" );
        Assert.True( studio.GlobalStatus.Text == UiText.Format( ShellText.WorkspaceImportedUnresolved, desk.Name, 1, incomplete ),
            "The import recognized an incomplete layout command: " + studio.GlobalStatus.Text );
        Execute( studio, "workspace-custom:" + desk.Id );
        studio.UpdateLayout();
        var tab = studio.Ribbon.Items.OfType<TabItem>().Single( item => item.Tag as string == desk.InitialTab );
        var unresolved = tab.GetLogicalDescendants().OfType<Button>().Single( button => button.Classes.Contains( "studio-unresolved-command" ) );
        Assert.True( !unresolved.IsEnabled && !studio.HandlesCommand( incomplete ) && preserved() && studio.Session.HasDrafts );
    }

    [ AvaloniaFact( DisplayName = "The ribbon editor builds a workspace's own tab from the command catalog by buttons alone, previews it with the ribbon's renderer, drags a placement, undoes an edit, refuses a taken name, and keeps nothing when cancelled" ) ]
    public void WorkspaceDesignerWorkflow()
    {
        var ( studio, booksPreserved, store, draft ) = OpenWithoutPreference( "workspaces.json" );

        // Cancel keeps the ribbon and the kept workspaces as they were.
        Execute( studio, "workspace-edit" );
        WorkspaceDesignRequest? asked = null;
        studio.DialogAnswers.WorkspaceDesign = request =>
        {
            asked = request;
            return Task.FromResult<CustomWorkspace?>( null );
        };
        Execute( studio, "workspace-customize" );
        Assert.True( asked is { Workspace: { Base: WorkspaceKind.Edit, Ribbons.Length: 0 }, TakenNames.Count: 0 } && asked.Workspace.Name == ShellText.NewWorkspaceName
            && asked.BuiltIn.Any( tab => tab.Tab == StudioRibbonTab.Home ) && asked.Catalog.Any( command => command.Id == "paste" )
            && !File.Exists( store ) && !studio.KeptWorkspaceNames().Any() && Untouched(),
            "A cancelled design changed something, or the editor was not given the open workspace" );

        // The real dialog, driven by its named controls only.
        string[] structure = [], reordered = [], undone = [], dragged = [], previewed = [];
        Button[] previewControls = [];
        var refusedTaken = false;
        var previewLive = false;
        studio.DialogAnswers.WorkspaceDesign = request =>
        {
            var designer = new WorkspaceDesignerDialog( request with
            {
                TakenNames = [ "Taken desk" ]
            } );
            var dialog = Track( new DialogViewWindow( designer ) );
            dialog.Show( studio );
            var rows = Find<ListBox>( dialog, "WorkspaceDesignerStructure" );
            var entryName = Find<TextBox>( dialog, "WorkspaceDesignerEntryName" );
            var catalog = Find<ListBox>( dialog, "WorkspaceDesignerCatalog" );
            var search = Find<TextBox>( dialog, "WorkspaceDesignerSearch" );

            // #412: the built-in tabs have the first page, and the workspace's own tabs are built on the second one.
            var pages = Find<TabControl>( dialog, "WorkspaceDesignerPages" );
            pages.SelectedIndex = 1;
            Dispatcher.UIThread.RunJobs();

            Assert.True( Action( "Save" ).IsEnabled && !Action( "AddGroup" ).IsEnabled && !Action( "AddCommand" ).IsEnabled && !Action( "Undo" ).IsEnabled && !entryName.IsEnabled,
                "An empty design offers edits that need a selection" );
            Press( Action( "AddTab" ) );
            entryName.Text = "Desk";
            Dispatcher.UIThread.RunJobs();
            Press( Action( "AddGroup" ) );
            entryName.Text = "Clipboard";
            Dispatcher.UIThread.RunJobs();
            Place( "paste" );
            var size = Find<ComboBox>( dialog, "WorkspaceDesignerSize" );
            size.SelectedItem = size.Items.OfType<object>().Single( option => option.ToString() == ShellText.CommandSizeLarge );
            Dispatcher.UIThread.RunJobs();
            Place( "new-style" );
            structure = Rows();

            // Moving the second command earlier swaps the two; Undo puts it back.
            Press( Action( "MoveUp" ) );
            reordered = Rows();
            Assert.True( !Action( "MoveUp" ).IsEnabled && Action( "MoveDown" ).IsEnabled, "The first command of a group can still move earlier" );
            Press( Action( "Undo" ) );
            undone = Rows();

            // Dragging the second placement onto the first with the mouse does the same; the preview is the ribbon's own drawing.
            dialog.UpdateLayout();
            dialog.MouseDown( RowCentre( 3 ), MouseButton.Left );
            dialog.MouseMove( RowCentre( 2 ) );
            dialog.MouseUp( RowCentre( 2 ), MouseButton.Left );
            Dispatcher.UIThread.RunJobs();
            dragged = Rows();
            dialog.UpdateLayout();
            var preview = Find<Border>( dialog, "WorkspaceDesignerPreview" );
            // #709. The designer has two borders and previously clipped the last DIP of the live ribbon.
            Assert.True( preview.Child is { Bounds.Height: 66 } );
            previewControls = [ .. preview.GetLogicalDescendants().OfType<Button>().Where( button => button.Tag is string ) ];
            previewed = [ .. previewControls.Select( button => ( string ) button.Tag! ) ];
            previewLive = preview is { IsVisible: true, IsHitTestVisible: false, Bounds.Height: > 0 } && previewControls.All( button => studio.Commands[ ( string ) button.Tag! ].Contains( button ) );
            Press( Action( "Undo" ) );
            Assert.True( Rows().SequenceEqual( structure ), "Undo did not put a dragged placement back" );

            pages.SelectedIndex = 0;
            var builtIn = Find<ListBox>( dialog, "WorkspaceDesignerBuiltInTabs" );
            builtIn.SelectedItem = builtIn.Items.Single( row => row!.ToString() == Row( request.BuiltIn.Single( tab => tab.Tab == StudioRibbonTab.Home ).Title, ShellText.TabInHeader ) );
            var place = Find<ComboBox>( dialog, "WorkspaceDesignerTabPlace" );
            place.SelectedItem = place.Items.Single( option => option!.ToString() == ShellText.TabHidden );
            Dispatcher.UIThread.RunJobs();
            SaveCapture( dialog, "workspace-designer-tabs.png" );
            pages.SelectedIndex = 1;
            var initial = Find<ComboBox>( dialog, "WorkspaceDesignerInitial" );
            initial.SelectedItem = initial.Items.OfType<object>().Single( option => option.ToString() == "Desk" );
            var name = Find<TextBox>( dialog, "WorkspaceDesignerName" );
            name.Text = "taken DESK";
            Dispatcher.UIThread.RunJobs();
            refusedTaken = !Action( "Save" ).IsEnabled && Find<TextBlock>( dialog, "WorkspaceDesignerError" ).Text == ShellText.WorkspaceNameTaken;
            name.Text = "Writing desk";
            Dispatcher.UIThread.RunJobs();
            Assert.True( Action( "Save" ).IsEnabled, "A valid design cannot be saved: " + Find<TextBlock>( dialog, "WorkspaceDesignerError" ).Text );
            SaveCapture( dialog, "workspace-designer.png" );
            var designed = designer.Candidate();
            dialog.Close();
            return Task.FromResult( designed );

            Button Action( string id ) => Find<Button>( dialog, "WorkspaceDesigner" + id );
            string[] Rows() => [ .. rows.Items.OfType<object>().Select( row => row.ToString()!.Trim() ) ];

            void Place( string command )
            {
                search.Text = command;
                Dispatcher.UIThread.RunJobs();
                var definition = request.Catalog.Single( entry => entry.Id == command );
                catalog.SelectedItem = catalog.Items.OfType<object>().Single( option => option.ToString() == UiText.Format( ControlsText.TwoPartDetail, definition.Title, definition.Category ) );
                Dispatcher.UIThread.RunJobs();
                Press( Action( "AddCommand" ) );
            }

            Point RowCentre( int row ) => rows.ContainerFromIndex( row )!.TranslatePoint( new( 24, 8 ), dialog )!.Value;
        };
        Execute( studio, "workspace-customize" );
        var pasteTitle = asked!.Catalog.Single( command => command.Id == "paste" ).Title;
        var styleTitle = asked.Catalog.Single( command => command.Id == "new-style" ).Title;
        Assert.True( structure.SequenceEqual( [ "Desk", "Clipboard", Row( pasteTitle, ShellText.CommandSizeLarge ), Row( styleTitle, ShellText.CommandSizeSmall ) ] ),
            "The structure does not list the tab, group and placements: " + string.Join( " | ", structure ) );
        Assert.True( reordered.SequenceEqual( [ "Desk", "Clipboard", structure[ 3 ], structure[ 2 ] ] ) && undone.SequenceEqual( structure ), "Move earlier and Undo did not reorder and restore the placements" );
        Assert.True( dragged.SequenceEqual( reordered ) && previewed.SequenceEqual( [ "new-style", "paste" ] ) && previewLive,
            "Dragging did not reorder the placements, or the preview is not the ribbon's drawing of them: " + string.Join( " | ", dragged ) + " / " + string.Join( ", ", previewed ) );
        Assert.True( previewControls.All( button => !studio.Commands[ ( string ) button.Tag! ].Contains( button ) ), "A closed editor left its preview controls in the command registry" );
        Assert.True( refusedTaken, "A name another kept workspace uses can be saved" );

        // The saved design is kept, opened at once on its own tab, and Home is hidden while its commands stay the registered ones.
        studio.UpdateLayout();
        var own = studio.Ribbon.Items.OfType<TabItem>().Single( tab => tab.Header as string == "Desk" );
        var placed = own.GetLogicalDescendants().OfType<Button>().ToArray();
        Assert.True( studio.KeptWorkspaceNames().SequenceEqual( [ "Writing desk" ] ) && File.Exists( store ) && studio.GlobalStatus.Text == UiText.Format( ShellText.WorkspaceKept, "Writing desk" )
            && ReferenceEquals( studio.Ribbon.SelectedItem, own ) && Untouched(),
            "The design was not kept and opened: " + studio.GlobalStatus.Text + " / opens with " + ( studio.Ribbon.SelectedItem as TabItem )?.Header + " / " + string.Join( ", ", studio.KeptWorkspaceNames() ) );
        Assert.True( studio.Ribbon.Items.OfType<TabItem>().Where( tab => tab.IsVisible ).All( tab => tab.Tag is not StudioRibbonTab.Home )
            && placed.Select( button => button.Tag as string ).SequenceEqual( [ "paste", "new-style" ] ) && placed[ 0 ].Classes.Contains( "studio-ribbon-large" )
            && placed.All( button => studio.Commands[ ( string ) button.Tag! ].Contains( button ) ),
            "The custom tab does not hold the placed commands in order while Home is hidden" );

        // Customizing the open custom workspace edits it in place: its own name is not taken, and saving replaces it.
        studio.DialogAnswers.WorkspaceDesign = request =>
        {
            asked = request;
            return Task.FromResult( CustomRibbonEditing.Rename( request.Workspace, new( 0 ), "Bench" ) );
        };
        Execute( studio, "workspace-customize" );
        Assert.True( asked.TakenNames.Count == 0 && asked.Workspace is { Name: "Writing desk", Ribbons.Length: 1 } && studio.KeptWorkspaceNames().SequenceEqual( [ "Writing desk" ] )
            && studio.Ribbon.Items.OfType<TabItem>().Count( tab => tab.Header as string is "Bench" or "Desk" ) == 1 && Untouched(),
            "Editing the open custom workspace did not replace it in place" );
        studio.CloseTestSession();
        return;

        bool Untouched() => studio.Session.Open( BookSide.Revision, "book.xhtml" ).Draft == draft && booksPreserved();

        static void Press( Button button )
        {
            button.RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
            Dispatcher.UIThread.RunJobs();
        }

        string Row( string title, string size ) => UiText.Format( ControlsText.TwoPartDetail, title, size );
    }

    // #412: "set primary/optional/hidden tabs, reorder tabs", "name/duplicate/rename/delete" and "custom workspaces must appear in the
    // same header picker"; switching "must not write or apply EPUB content". The header's own order (#470) returns with the built-in
    // workspace. Choosing that one while a workspace based on it was open used to answer only that it was already open.
    [ AvaloniaFact( DisplayName = "A workspace of one's own orders the header, offers tabs under More tabs, gives way to its built-in workspace, takes a new name and leaves when deleted, without touching the draft" ) ]
    public void OwnWorkspaceInHeader()
    {
        var ( studio, booksPreserved, store, draft ) = OpenWithoutPreference( "workspaces.json" );
        Execute( studio, "workspace-edit" );
        var builtIn = Pages();
        studio.DialogAnswers.WorkspaceDesign = request => Task.FromResult<CustomWorkspace?>( request.Workspace with
        {
            Name = "Evening desk",
            Tabs = [ StudioRibbonTab.View, StudioRibbonTab.Proofing, StudioRibbonTab.Home ],
            Optional = [ StudioRibbonTab.Insert ],
            InitialTab = nameof( StudioRibbonTab.Proofing )
        } );
        Execute( studio, "workspace-customize" );
        studio.UpdateLayout();
        Assert.True( Shown().SequenceEqual( [ StudioRibbonTab.View, StudioRibbonTab.Proofing, StudioRibbonTab.Home ] ) && Selected() is StudioRibbonTab.Proofing && Untouched(),
            "The header does not show the workspace's tabs in its order: " + string.Join( ", ", Shown() ) );

        // A tab on request opens from More tabs and takes its place behind the others.
        var more = OpenMoreTabs( studio );
        var insert = Assert.IsType<MenuItem>( Assert.Single( more.Items ) );
        insert.RaiseEvent( new RoutedEventArgs( MenuItem.ClickEvent ) );
        more.Hide();
        Dispatcher.UIThread.RunJobs();
        Assert.True( Selected() is StudioRibbonTab.Insert && Shown()[ ^ 1 ] is StudioRibbonTab.Insert && Equals( insert.Header, RibbonTab( studio, StudioRibbonTab.Insert ).Header ),
            "More tabs does not open exactly the tab on request: " + insert.Header );

        // Only the open workspace is marked in the picker, and its built-in workspace is a choice beside it.
        var own = Marked();
        Assert.StartsWith( "workspace-custom:", own, StringComparison.Ordinal );
        Execute( studio, "workspace-edit" );
        Assert.True( Pages().SequenceEqual( builtIn ) && Selected() is StudioRibbonTab.Insert && Marked() == "workspace-edit"
            && studio.GlobalStatus.Text == UiText.Format( ShellText.WorkspaceOpened, StudioWorkspaces.Title( WorkspaceKind.Edit ) ) && Untouched(),
            "The built-in workspace did not take over with the header's own order: " + string.Join( ", ", Pages() ) );

        // A cancelled dialog leaves the file alone. The open workspace takes its new name and keeps its tabs.
        Execute( studio, own );
        var before = File.ReadAllText( store );
        studio.DialogAnswers.ManageWorkspaces = _ => Task.FromResult<ImmutableArray<CustomWorkspace>?>( null );
        Execute( studio, "workspace-manage" );
        Assert.Equal( before, File.ReadAllText( store ) );
        studio.DialogAnswers.ManageWorkspaces = kept =>
        {
            ManageWorkspacesDialog manage = new( kept, StudioWorkspaces.Title );
            object? applied = null;
            manage.CloseRequested += result => applied = result;
            var dialog = Track( new DialogViewWindow( manage ) );
            dialog.Show( studio );
            Find<ListBox>( dialog, "ManagedWorkspaces" ).SelectedIndex = 0;
            Dispatcher.UIThread.RunJobs();
            Press( "ManagedWorkspaceDuplicate" );
            Find<TextBox>( dialog, "ManagedWorkspaceName" ).Text = "Morning desk";
            Dispatcher.UIThread.RunJobs();
            Press( "ManagedWorkspaceRename" );
            SaveCapture( dialog, "manage-workspaces.png" );
            Press( "ManagedWorkspacesApply" );
            return Task.FromResult( ( ImmutableArray<CustomWorkspace>? ) applied );

            void Press( string name )
            {
                Find<Button>( dialog, name ).RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
                Dispatcher.UIThread.RunJobs();
            }
        };
        Execute( studio, "workspace-manage" );
        Assert.Equal( [ "Morning desk", "Evening desk (2)" ], studio.KeptWorkspaceNames() );
        Assert.True( Marked() == own && Shown()[ 0 ] is StudioRibbonTab.View && PickerName() == "Morning desk" && studio.GlobalStatus.Text == UiText.Format( ShellText.KeptWorkspacesUpdated, 2 ),
            "The open workspace did not take its new name: " + PickerName() );

        // Deleting the open workspace leaves its built-in one with the panels and the draft as they are.
        studio.DialogAnswers.ManageWorkspaces = kept => Task.FromResult<ImmutableArray<CustomWorkspace>?>( CustomWorkspaces.Delete( kept, kept[ 0 ] ) );
        Execute( studio, "workspace-manage" );
        Assert.Equal( [ "Evening desk (2)" ], studio.KeptWorkspaceNames() );
        Assert.True( Marked() == "workspace-edit" && Pages().SequenceEqual( builtIn ) && studio.State.ActiveWorkspace == WorkspaceKind.Edit && Untouched(), "A deleted workspace stayed open" );
        Execute( studio, own );
        Assert.Equal( ShellText.WorkspaceNoLongerKept, studio.GlobalStatus.Text );
        studio.CloseTestSession();
        return;

        StudioRibbonTab[] Pages() => [ .. studio.Ribbon.Items.OfType<TabItem>().Select( tab => tab.Tag ).OfType<StudioRibbonTab>() ];

        StudioRibbonTab[] Shown() => ShownRibbonTabs( studio );

        object? Selected() => ( studio.Ribbon.SelectedItem as TabItem )?.Tag;

        string Marked() => ( string ) LayoutPickerRows( studio, "studio-workspace-choice" ).Single( row => row.Classes.Contains( "selected" ) ).Tag!;

        string? PickerName() => studio.GetVisualDescendants().OfType<Button>().Single( button => button.Classes.Contains( "studio-layout-picker" ) ).GetVisualDescendants().OfType<TextBlock>().Single().Text;

        bool Untouched() => studio.Session.Open( BookSide.Revision, "book.xhtml" ).Draft == draft && booksPreserved();
    }
}
