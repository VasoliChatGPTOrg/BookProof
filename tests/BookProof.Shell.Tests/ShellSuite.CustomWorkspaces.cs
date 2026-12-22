using System.Collections.Immutable;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Vipl.BookProof.Ribbon;
using Vipl.BookProof.Shell.Dialogs;
using Vipl.BookProof.Shell.Localization;
using Vipl.BookProof.UI.Dialogs;
using Vipl.BookProof.UI.Localization;
using Xunit;

namespace Vipl.BookProof.Shell.Tests;

public sealed partial class ShellSuite
{
    private static CustomWorkspace Desk( string id, string name ) => new( id,
        name,
        WorkspaceKind.Edit,
        [ StudioRibbonTab.Home, StudioRibbonTab.View ],
        [],
        nameof( StudioRibbonTab.Home ),
        [],
        EditingArrangement.Editing,
        WorkspaceLayoutKind.Edit,
        null );

    // #412: "set primary/optional/hidden tabs, reorder tabs", "start from an existing or blank definition" and "reset". The
    // dialog must not offer Save for a workspace without a tab, and every step can be undone.
    [ AvaloniaFact( DisplayName = "The workspace designer orders and places built-in tabs, starts blank, resets to the built-in workspace and undoes every step" ) ]
    public void DesignerPlacesBuiltInTabs()
    {
        var basis = EditLayout with
        {
            Tabs = [ StudioRibbonTab.Home, StudioRibbonTab.Insert, StudioRibbonTab.View ],
            Optional = [ StudioRibbonTab.Proofing ]
        };
        ( StudioRibbonTab, string )[] builtIn = [ ( StudioRibbonTab.Home, "Home" ), ( StudioRibbonTab.Insert, "Insert" ), ( StudioRibbonTab.Proofing, "Proofing" ), ( StudioRibbonTab.View, "View" ) ];
        using WorkspaceDesignerDialog designer = new( new( Desk( "desk", "Desk" ), basis, [], builtIn, [] ) );
        var tabs = Named<ListBox>( "WorkspaceDesignerBuiltInTabs" );
        var place = Named<ComboBox>( "WorkspaceDesignerTabPlace" );
        string[] basic = [ Row( "Home", ShellText.TabInHeader ), Row( "View", ShellText.TabInHeader ), Row( "Insert", ShellText.TabHidden ), Row( "Proofing", ShellText.TabHidden ) ];
        Assert.Equal( basic, Rows() );
        Assert.False( Named<Button>( "WorkspaceDesignerUndo" ).IsEnabled );

        // The buttons say how far the selected tab can move, and a hidden tab has no place to move from.
        Assert.True( Moves() == ( false, true ) && ReferenceEquals( tabs.SelectedItem, tabs.Items[ 0 ] ) );
        Press( "WorkspaceDesignerTabLater" );
        Assert.True( Moves() == ( true, false ) && Selected() == Row( "Home", ShellText.TabInHeader ) );
        Select( "Insert" );
        Assert.Equal( ( false, false ), Moves() );

        // The choice moves the tab, keeps it selected and is an edit of its own.
        Put( ShellText.TabInHeader );
        Select( "Proofing" );
        Put( ShellText.TabUnderMoreTabs );
        Assert.Equal( [ Row( "View", ShellText.TabInHeader ), Row( "Home", ShellText.TabInHeader ), Row( "Insert", ShellText.TabInHeader ), Row( "Proofing", ShellText.TabUnderMoreTabs ) ],
            Rows() );
        Assert.True( Selected() == Row( "Proofing", ShellText.TabUnderMoreTabs ) && designer.Candidate() is { InitialTab: nameof( StudioRibbonTab.Home ) } built
            && built.Tabs.SequenceEqual( [ StudioRibbonTab.View, StudioRibbonTab.Home, StudioRibbonTab.Insert ] ) && built.Optional.SequenceEqual( [ StudioRibbonTab.Proofing ] ) );

        Press( "WorkspaceDesignerBlank" );
        Assert.True( Rows().All( row => row.EndsWith( ShellText.TabHidden, StringComparison.Ordinal ) ) && !Named<Button>( "WorkspaceDesignerSave" ).IsEnabled
            && !string.IsNullOrEmpty( Named<TextBlock>( "WorkspaceDesignerError" ).Text ),
            "A workspace without a tab can be saved" );
        Press( "WorkspaceDesignerReset" );
        Assert.True( Named<Button>( "WorkspaceDesignerSave" ).IsEnabled && designer.Candidate() is { Id: "desk", Name: "Desk", InitialTab: nameof( StudioRibbonTab.Home ) } again
            && again.Tabs.SequenceEqual( basis.Tabs ) && again.Optional.SequenceEqual( basis.Optional ) );

        // Undo goes back over Reset, Start blank, both choices and the move, and then has nothing left.
        for ( var step = 0; step < 5; step ++ )
        {
            Assert.True( Named<Button>( "WorkspaceDesignerUndo" ).IsEnabled, "Only " + step + " steps can be undone" );
            Press( "WorkspaceDesignerUndo" );
        }

        Assert.False( Named<Button>( "WorkspaceDesignerUndo" ).IsEnabled );
        Assert.Equal( basic, Rows() );
        return;

        T Named<T>( string name ) where T : Control => designer.Names.Find<T>( name )!;

        void Press( string name ) => PressButton( Named<Button>( name ) );

        string[] Rows() => [ .. tabs.Items.Select( row => row!.ToString()! ) ];

        string? Selected() => tabs.SelectedItem?.ToString();

        void Select( string title ) => tabs.SelectedItem = tabs.Items.Single( row => row!.ToString()!.StartsWith( title, StringComparison.Ordinal ) );

        void Put( string title ) => place.SelectedItem = place.Items.Single( option => option!.ToString() == title );

        ( bool, bool ) Moves() => ( Named<Button>( "WorkspaceDesignerTabEarlier" ).IsEnabled, Named<Button>( "WorkspaceDesignerTabLater" ).IsEnabled );
    }

    // #412: "name/duplicate/rename/delete". The list changes only when the person confirms, as for saved layouts (#363).
    [ AvaloniaFact( DisplayName = "The dialog of kept workspaces refuses a taken name, copies and deletes the selected one, and returns its own list on Apply" ) ]
    public void ManageWorkspacesDialogEditsItsOwnList()
    {
        ImmutableArray<CustomWorkspace> kept = [ Desk( "desk", "Desk" ), Desk( "bench", "Bench" ) ];
        using ManageWorkspacesDialog dialog = new( kept, kind => kind.ToString() );
        object? result = null;
        dialog.CloseRequested += closed => result = closed;
        var list = Named<ListBox>( "ManagedWorkspaces" );
        var name = Named<TextBox>( "ManagedWorkspaceName" );
        Assert.True( list.ItemCount == 2 && !name.IsEnabled && !Named<Button>( "ManagedWorkspaceRename" ).IsEnabled && Named<TextBlock>( "ManagedWorkspaceNote" ).Text == ShellText.ManageWorkspacesHelp );

        list.SelectedIndex = 0;
        Type( "bench" );
        Assert.False( Named<Button>( "ManagedWorkspaceRename" ).IsEnabled, "Another workspace's name can be given" );
        Type( "Evening" );
        PressButton( Named<Button>( "ManagedWorkspaceRename" ) );
        Assert.True( list.SelectedItem is ListBoxItem { Tag: "Evening" } && !Named<Button>( "ManagedWorkspaceRename" ).IsEnabled );
        PressButton( Named<Button>( "ManagedWorkspaceDuplicate" ) );
        list.SelectedIndex = 2;
        PressButton( Named<Button>( "ManagedWorkspaceDelete" ) );
        PressButton( Named<Button>( "ManagedWorkspacesApply" ) );
        Assert.True( result is ImmutableArray<CustomWorkspace> and [ { Id: "desk", Name: "Evening" }, { Name: "Evening (2)" } copy ] && copy.Id is not ( "desk" or "bench" ) );
        Assert.Equal( [ "Desk", "Bench" ], kept.Select( workspace => workspace.Name ) );

        list.SelectedIndex = 0;
        PressButton( Named<Button>( "ManagedWorkspaceDelete" ) );
        list.SelectedIndex = 0;
        PressButton( Named<Button>( "ManagedWorkspaceDelete" ) );
        Assert.Equal( ShellText.NoKeptWorkspaces, Named<TextBlock>( "ManagedWorkspaceNote" ).Text );
        return;

        T Named<T>( string id ) where T : Control => dialog.Names.Find<T>( id )!;

        void Type( string text )
        {
            name.Text = text;
            Dispatcher.UIThread.RunJobs();
        }
    }

    // #412 and #651. The kept list belongs to the person, not to a window: a confirmed list is written once, a change that another
    // window stored meanwhile stays, and the open workspace follows its new name or its deletion.
    [ AvaloniaFact( DisplayName = "Managing kept workspaces writes a confirmed list once, tells the open workspace, and leaves another window's change alone" ) ]
    public async Task ManageKeptWorkspaces()
    {
        var desk = Desk( "desk", "Desk" );
        ImmutableArray<CustomWorkspace> kept = [ desk, Desk( "bench", "Bench" ) ];
        var ( writes, closed, stored ) = ( 0, false, true );
        List<string?> followed = [];
        string? status = null;
        WorkspaceLibrary library = new( () => kept, next =>
        {
            writes ++;
            kept = stored ? next : kept;
            return stored;
        }, _ => true, () => closed );

        Assert.True( await Manage( desk, _ => null ) is null && writes == 0 && followed.Count == 0, "A cancelled dialog changed something" );
        Assert.Equal( ControlsText.Format( ShellText.KeptWorkspacesUpdated, 2 ), await Manage( desk, entries => CustomWorkspaces.Rename( entries, entries[ 0 ], "Evening" ) ) );
        Assert.True( writes == 1 && kept[ 0 ] is { Id: "desk", Name: "Evening" } && followed is [ "Evening" ] );

        // Another workspace is open, or none of the kept ones: nothing follows.
        await Manage( null, entries => entries.RemoveAt( 1 ) );
        Assert.True( kept is [ { Name: "Evening" } ] && followed.Count == 1 );

        // A second window keeps a workspace while the dialog is open.
        var late = Desk( "late", "Late" );
        Assert.Equal( ShellText.WorkspaceCouldNotBeStored, await Manage( desk, entries =>
        {
            kept = entries.Add( late );
            return [];
        } ) );
        Assert.True( writes == 2 && kept is [ { Id: "desk" }, { Id: "late" } ] && followed.Count == 1, "The change of another window was overwritten" );

        stored = false;
        Assert.Equal( ShellText.WorkspaceCouldNotBeStored, await Manage( desk, _ => [] ) );
        stored = true;
        await Manage( desk, _ =>
        {
            closed = true;
            return [];
        } );
        Assert.True( writes == 3 && kept.Length == 2 && followed.Count == 1, "A refused write or a closed window changed the kept workspaces" );
        closed = false;
        await Manage( desk, entries => CustomWorkspaces.Delete( entries, entries[ 0 ] ) );
        Assert.True( kept is [ { Id: "late" } ] && followed is [ "Evening", null ], "The open workspace did not learn that it was deleted" );
        return;

        async Task<string?> Manage( CustomWorkspace? open, Func<ImmutableArray<CustomWorkspace>, ImmutableArray<CustomWorkspace>?> edit )
        {
            status = null;
            await library.ManageAsync( open, entries => Task.FromResult( edit( entries ) ), workspace => followed.Add( workspace?.Name ), message => status = message );
            return status;
        }
    }

    private static string Row( string title, string place ) => ControlsText.Format( ControlsText.TwoPartDetail, title, place );

    private static void PressButton( Button button )
    {
        button.RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
        Dispatcher.UIThread.RunJobs();
    }
}
