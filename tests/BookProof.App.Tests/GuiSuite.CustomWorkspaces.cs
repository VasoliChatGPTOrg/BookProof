using Avalonia.LogicalTree;

internal sealed partial class GuiSuite
{
    private void CustomWorkspaceWorkflow() => Test( "A workspace is exported and imported as a whole, kept with the preferences, opened from the picker without touching drafts, and a collision, a cancelled choice or a bad file changes nothing it should not",
        () =>
    {
        var ( studio, booksPreserved, store, draft ) = OpenWithoutPreference( "workspaces.json" );
        string[] Kept() => [ .. studio.KeptWorkspaceNames() ];
        bool Untouched() => studio.Session.Open( BookSide.Revision, "book.xhtml" ).Draft == draft && booksPreserved();
        string[] PickerRows() => [ .. LayoutPickerRows( studio, "studio-custom-workspace" ).Select( row => ( string ) ToolTip.GetTip( row )! ) ];

        // Export writes the open built-in workspace with the arrangement it has now; nothing in the project changes.
        Execute( studio, "workspace-review" );
        var file = Path.Combine( temp, "review-desk.bpworkspace" );
        string? suggested = null;
        studio.Files.SavePath = ( name, pattern ) =>
        {
            suggested = name + "|" + pattern;
            return Task.FromResult<string?>( file );
        };
        Execute( studio, "workspace-export" );
        var exported = CustomWorkspaceFile.Parse( File.ReadAllText( file ), _ => true ).Workspace;
        Check( suggested == FilePatterns.WorkspaceFileName( UiText.WorkspaceReviewTitle ) + "|" + FilePatterns.WorkspacePattern && exported is { Base: WorkspaceKind.Review, Layout: WorkspaceLayoutKind.Edit, Preset: not null } && exported.Preset.InspectorHidden == studio.State.InspectorHidden
            && exported.Name == UiText.WorkspaceReviewTitle && exported.Tabs.SequenceEqual( WorkspaceCatalog.For( WorkspaceKind.Review ).Tabs )
            && studio.GlobalStatus.Text == UiText.Format( UiText.WorkspaceExported, exported.Name, "review-desk.bpworkspace" ) && Kept().Length == 0 && Untouched(),
            "The open workspace was not exported as it is: " + studio.GlobalStatus.Text );

        // A definition with its own tab over a hidden source tab and a command unknown here is imported whole.
        exported.Preset!.InspectorHidden = true;
        var desk = exported with
        {
            Id = "desk-1",
            Name = "Proofing desk",
            InitialTab = "my-tools",
            Ribbons = [ new( "my-tools", "My tools", [ new( "clipboard", "Clipboard", [ new( "paste", RibbonCommandSize.Large ), new( "future-command", RibbonCommandSize.Icon ) ] ) ] ) ]
        };
        File.WriteAllText( file, CustomWorkspaceFile.Serialize( desk ) );
        studio.Files.Pick = ( _, patterns ) => Task.FromResult<string?>( patterns.Contains( FilePatterns.WorkspacePattern ) ? file : null );
        Execute( studio, "workspace-import" );
        Check( Kept().SequenceEqual( [ "Proofing desk" ] ) && File.Exists( store )
            && studio.GlobalStatus.Text == UiText.Format( UiText.WorkspaceImportedUnresolved, "Proofing desk", 1, "future-command" ) && Untouched(),
            "The workspace was not imported with its unresolved command named: " + studio.GlobalStatus.Text );
        Check( PickerRows().SequenceEqual( [ UiText.Format( UiText.TwoPartDetail, "Proofing desk", UiText.WorkspaceReviewTitle ) ] ), "The picker does not list the kept workspace: " + string.Join( ", ", PickerRows() ) );

        // Opening it from another workspace restores its built-in workspace and arrangement; the draft and books stay.
        Execute( studio, "workspace-edit", "layout-reset" );
        Check( studio.State.ActiveWorkspace == WorkspaceKind.Edit && !studio.State.InspectorHidden, "The Edit workspace did not open with its Inspector" );
        Execute( studio, "workspace-custom:desk-1" );
        Check( studio.State.ActiveWorkspace == WorkspaceKind.Review && studio.State.InspectorHidden
            && studio.GlobalStatus.Text == UiText.Format( UiText.CustomWorkspaceOpenedUnresolved, "Proofing desk", 1 ) && Untouched(),
            "The kept workspace was not opened over its built-in one: " + studio.GlobalStatus.Text );

        // Its own tab is drawn by the ribbon's command controls: Paste is the registered command although Home is hidden.
        studio.UpdateLayout();
        TabItem[] Tabs() => [ .. studio.Ribbon.Items.OfType<TabItem>().Where( tab => tab.IsVisible ) ];
        var own = studio.Ribbon.Items.OfType<TabItem>().Single( tab => tab.Tag as string == "my-tools" );
        var placed = own.GetLogicalDescendants().OfType<Button>().ToArray();
        var paste = placed.Single( button => button.Tag as string == "paste" );
        Check( ReferenceEquals( studio.Ribbon.SelectedItem, own ) && own.Header as string == "My tools" && Tabs().All( tab => tab.Tag is not StudioRibbonTab.Home )
            && Tabs().Count( tab => tab.Tag is StudioRibbonTab.Proofing or StudioRibbonTab.View ) == 2,
            "The header does not show the workspace's own tab beside only the built-in tabs it names: " + string.Join( ", ", Tabs().Select( tab => tab.Header ) ) );
        Check( paste.Classes.Contains( "studio-ribbon-large" ) && studio.Commands[ "paste" ].Contains( paste ) && paste.IsEnabled == ( studio.CommandUnavailable( "paste" ) is null )
            && placed.Single( button => button.Classes.Contains( "studio-unresolved-command" ) ) is { IsEnabled: false } missing
            && ToolTip.GetTip( missing ) as string == UiText.Format( UiText.UnresolvedWorkspaceCommand, "future-command" ),
            "The placed commands are not the ribbon's own controls, or the unknown command is not shown disabled" );
        Check( studio.GetVisualDescendants().OfType<Button>().Single( button => button.Classes.Contains( "studio-layout-picker" ) ).GetVisualDescendants().OfType<TextBlock>().Any( text => text.Text == "Proofing desk" ),
            "The picker does not name the open custom workspace" );
        SaveCapture( studio, "custom-workspace-ribbon.png" );

        // Exporting the open custom workspace keeps its own tab and the unknown command exactly.
        var again = Path.Combine( temp, "desk-again.bpworkspace" );
        studio.Files.SavePath = ( _, _ ) => Task.FromResult<string?>( again );
        Execute( studio, "workspace-export" );
        var round = CustomWorkspaceFile.Parse( File.ReadAllText( again ), _ => true ).Workspace;
        Check( round is { Id: "desk-1", Name: "Proofing desk", InitialTab: "my-tools" } && CustomWorkspaces.PlacedCommands( round ).SequenceEqual( [ "paste", "future-command" ] )
            && round.Ribbons[ 0 ].Groups[ 0 ].Commands[ 1 ].Size == RibbonCommandSize.Icon,
            "The custom tab did not survive opening and exporting" );

        // Leaving the workspace removes its tab and takes its controls out of the command registry.
        Execute( studio, "workspace-edit" );
        Check( !studio.Ribbon.Items.Contains( own ) && !studio.Commands[ "paste" ].Contains( paste ) && Tabs().Any( tab => tab.Tag is StudioRibbonTab.Home ),
            "The custom tab outlived its workspace" );

        // A second window of the same person reads the same preferences, as after a restart.
        var other = OpenRevision( NavigationBook() );
        Check( other.KeptWorkspaceNames().SequenceEqual( [ "Proofing desk" ] ), "Another window does not see the kept workspace" );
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
        Check( collided == "Proofing desk" && File.ReadAllText( store ) == before && studio.GlobalStatus.Text == UiText.Format( UiText.WorkspaceImportCancelled, "review-desk.bpworkspace" ),
            "A cancelled collision changed the kept workspaces: " + studio.GlobalStatus.Text );
        studio.Answers.WorkspaceCollision = _ => Task.FromResult( ConfirmationChoice.Save );
        Execute( studio, "workspace-import" );
        Check( Kept().SequenceEqual( [ "Proofing desk", "Proofing desk (2)" ] ), "Keep both did not add a numbered copy: " + string.Join( ", ", Kept() ) );
        studio.Answers.WorkspaceCollision = _ => Task.FromResult( ConfirmationChoice.Replace );
        Execute( studio, "workspace-import" );
        Check( Kept().SequenceEqual( [ "Proofing desk (2)", "Proofing desk" ] ), "Replace did not swap the collided workspace: " + string.Join( ", ", Kept() ) );

        // A contradictory or foreign file is refused as a whole with its reason.
        before = File.ReadAllText( store );
        void Refused( string text, string reason )
        {
            File.WriteAllText( file, text );
            Execute( studio, "workspace-import" );
            Check( File.ReadAllText( store ) == before && studio.GlobalStatus.Text == UiText.Format( UiText.WorkspaceImportRefused, "review-desk.bpworkspace", reason ) && Untouched(),
                "A file that is not a usable workspace changed the kept workspaces: " + studio.GlobalStatus.Text );
        }

        Refused( CustomWorkspaceFile.Serialize( desk ).Replace( "\"initialTab\": \"my-tools\"", "\"initialTab\": \"Home\"", StringComparison.Ordinal ),
            BookProof.Core.Localization.ErrorText.Format( BookProof.Core.Localization.ErrorText.WorkspaceInitialTabNotOffered, "Home" ) );
        Refused( "{ not a workspace", BookProof.Core.Localization.ErrorText.TheWorkspaceFileCannotBeRead );

        File.Delete( store );
        studio.CloseTestSession();
    } );
}
