using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Vipl.BookProof.Ribbon;

namespace Vipl.BookProof.App.Tests;

public sealed partial class ShellChecks
{
    // #744. Each StudioWindow owns one project. A decision for one book must not touch drafts in another.
    [ Trait( "Category", "WindowsAcceptance" ) ]
    [ AvaloniaFact( DisplayName = "Closing two dirty projects saves one and leaves the other's valid and invalid drafts until discard" ) ]
    public void CloseIndependentBooks()
    {
        var saving = OpenRevision( Sample( "revision.epub" ) );
        var destination = Path.Combine( TempDirectory, "closing-first.bookproof" );
        Pump( saving.SaveProjectToAsync( destination ) );
        RewriteDraft( saving, "book.xhtml", "OCR error", "Saved on close" );
        saving.Answers.Unsaved = () => Task.FromResult( ConfirmationChoice.Save );

        var keeping = OpenRevision( NavigationBook() );
        var valid = RewriteDraft( keeping, "book.xhtml", "OCR error", "Keep this chapter" );
        var invalid = WriteDraft( keeping, "second.xhtml", "<html" );
        keeping.Answers.Unsaved = () => Task.FromResult( ConfirmationChoice.Cancel );
        keeping.Close();
        saving.Close();
        WaitForUi( () => !saving.IsVisible );

        var reading = ReviewProject.LoadAsync( destination );
        Pump( reading );
        var saved = reading.GetAwaiter().GetResult().After!.GetDocumentSource( "book.xhtml" );
        Assert.Contains( "Saved on close", saved, StringComparison.Ordinal );
        Assert.True( keeping.IsVisible );
        Assert.True( valid.Modified );
        Assert.Contains( "Keep this chapter", valid.Draft, StringComparison.Ordinal );
        Assert.Equal( "<html", invalid.Draft );
        Assert.NotNull( invalid.Error );
        SaveCapture( keeping, "win19-744-close-canceled-drafts.png" );
        keeping.Answers.Unsaved = () => Task.FromResult( ConfirmationChoice.Discard );
        keeping.Close();
        WaitForUi( () => !keeping.IsVisible );
    }

    /// <summary>The navigation book after one style edit gave it a stylesheet, with that stylesheet's path.</summary>
    private ( Book Book, string StylesheetPath ) NavigationBookWithStylesheet()
    {
        var seed = new EditingSession( new ReviewProject
        {
            After = NavigationBook()
        } );
        Pump( seed.ModifyStyleAsync( BookStyles.Defaults[ 0 ] with
        {
            Properties = new()
            {
                [ "font-size" ] = "12pt"
            }
        } ) );
        var book = seed.Project.After!;
        return ( book, book.Resources.Keys.Single( path => path.EndsWith( ".css", StringComparison.OrdinalIgnoreCase ) ) );
    }

    /// <summary>Whether the Code editor of the revision's first document holds this selection.</summary>
    private static bool RevisionBookSelectionIs( StudioWindow studio, int start, int length ) =>
        studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ].SelectionStart == start && studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ].SelectionLength == length;

    // Shared by the floating tool checks: the order of the tool tabs by their ids. One owner, required by the duplicate-code gate
    // (CodeMetrics clones); owner request 2026-12-06 to refactor instead of extending the test clone list.
    private static string?[] ToolTabOrder( TabControl tabs ) => [ .. tabs.Items.OfType<TabItem>().Select( tab => tab.Tag as string ) ];

    [ AvaloniaFact( DisplayName = "View panel toggles follow each panel's visibility, hide visible panels where they are docked and show hidden ones" ) ]
    public void ViewPanelTogglesFollowEachPanelVisibility()
    {
        var studio = OpenRevision( Sample( "revision.epub" ) );
        ResizeStudio( studio, 1480 );
        var dock = studio.ToolDock!;
        Assert.True( !studio.Commands.ContainsKey( "focus-changes" ) && studio.FindControl<TextBlock>( "StudioAppearanceStatus" ) is null,
            "The Panels drop-down or the theme name remained in the workspace chrome" );
        Assert.True( studio.InspectorHost.IsVisible && Marked( "inspector" ) && Marked( dock.SelectedId( DockRegion.Left )! ),
            "Visible panels were not marked in the View ribbon" );

        Execute( studio, "toggle-panel:inspector" );
        studio.UpdateLayout();
        Assert.True( !studio.InspectorHost.IsVisible && !Marked( "inspector" ) && dock.RegionFor( "inspector" ) == DockRegion.Right
            && AutomationProperties.GetName( Toggle( "inspector" ) )?.StartsWith( ShellText.Show, StringComparison.Ordinal ) == true,
            "Hiding the Inspector did not unmark its toggle or lost its dock region" );
        Execute( studio, "toggle-panel:inspector" );
        studio.UpdateLayout();
        Assert.True( studio.InspectorHost.IsVisible && Marked( "inspector" ) && dock.RegionFor( "inspector" ) == DockRegion.Right, "The Inspector toggle did not show it again" );

        var behind = new[] { "book", "changes" }.Single( pane => dock.SelectedId( DockRegion.Left ) != pane );
        var front = behind == "book" ? "changes" : "book";
        Execute( studio, "toggle-panel:" + behind );
        Assert.True( dock.SelectedId( DockRegion.Left ) == behind && Marked( behind ) && !Marked( front ), "A panel behind another tab was not brought forward" );

        Execute( studio, "toggle-panel:validation" );
        Pump( studio.ChangeToolDockAsync( "float", "validation" ) );
        Assert.True( dock.IsFloating( "validation" ) && Marked( "validation" ), "A floating panel was not marked as visible" );
        Execute( studio, "toggle-panel:validation" );
        Assert.True( dock.IsHidden( "validation" ) && !Marked( "validation" ), "The toggle did not hide the floating panel" );
        return;
        Button Toggle( string pane ) => CommandControls<Button>( studio, "toggle-panel:" + pane, StudioRibbonTab.View ).Single();
        bool Marked( string pane ) => Toggle( pane ).Classes.Contains( "studio-panel-shown" );
    }

    [ AvaloniaFact( DisplayName = "Inspector content renders in the single pane dock before and after redocking" ) ]
    public void InspectorContentRendersInSinglePaneDock()
    {
        var studio = OpenStudio();
        var dock = studio.ToolDock!;
        var inspector = dock.ContentFor( "inspector" );
        Execute( studio, "focus-inspector" );
        Find<TabControl>( studio, "StudioInspectorTabs" ).SelectedIndex = ( int ) InspectorTab.Css;
        studio.UpdateLayout();
        Assert.True( studio.GetVisualDescendants().Contains( inspector ) && inspector is { IsEffectivelyVisible: true, Bounds.Height: > 0 } );
        var cssPreview = Find<TextBox>( studio, "StudioParagraphCss" );
        Assert.True( cssPreview is { FontSize: 11, MinHeight: 180 } );

        Pump( studio.ChangeToolDockAsync( "float", "inspector" ) );
        var floating = dock.FloatingWindow( "inspector" )!;
        floating.UpdateLayout();
        Assert.True( floating.GetVisualDescendants().Contains( cssPreview ) && cssPreview is { FontSize: 11, MinHeight: 180 } );
        Assert.True( ReferenceEquals( floating.Owner, studio ) && !floating.ShowInTaskbar, "A floating tool window left its workspace or took a taskbar entry" );
        Pump( studio.ChangeToolDockAsync( "right", "inspector" ) );
        studio.UpdateLayout();
        Assert.True( studio.GetVisualDescendants().Contains( inspector ) && inspector is { IsEffectivelyVisible: true, Bounds.Height: > 0 } );
    }

    [ AvaloniaFact( DisplayName = "Docking transactions retain multiple HTML CSS drafts selections zoom and viewport context through direct engine and menu mutations" ) ]
    public void DockingTransactionsKeepDraftsAndViews()
    {
        var ( book, css ) = NavigationBookWithStylesheet();
        var baseline = Snapshot( book );
        var studio = OpenBooks( NavigationBook(), book );
        Execute( studio, "current-html" );
        Pump( studio.OpenDocumentTabAsync( new( BookSide.Revision, css ) ) );
        var cssEditor = studio.Views[ BookSide.Revision ].Editors[ css ];
        cssEditor.Select( 7, 3 );
        cssEditor.TextArea.Focus();
        var cssSelection = studio.State.ViewFor( BookSide.Revision, css ).Selection;
        studio.State.ViewFor( BookSide.Revision, "second.xhtml" ).Editor = EditorView.Code;
        Pump( studio.OpenDocumentTabAsync( new( BookSide.Revision, "second.xhtml" ) ) );
        var editor = studio.Views[ BookSide.Revision ].Editors[ "second.xhtml" ];
        editor.Text += "<!-- active draft retained -->";
        editor.Select( 12, 4 );
        editor.TextArea.Focus();
        ScrollSource( editor, 300 );
        Dispatcher.UIThread.RunJobs();
        var offset = editor.TextArea.TextView.ScrollOffset.Y;
        var draft = editor.Text;
        var other = WriteDraft( studio, "nav.xhtml", "<invalid" );
        var sourceScope = studio.State.Scope;
        var flow = studio.State.Flow;
        studio.ToolDock!.Dock( "validation", DockRegion.Left );
        studio.ToolDock.Float( "inspector" );
        studio.ToolDock.Dock( "find", DockRegion.Right );
        studio.ToolDock.Pin( "find", true );
        studio.ToolDock.Hide( "inspector" );
        Execute( studio, "focus-inspector" );
        Assert.True( ReferenceEquals( editor, studio.Views[ BookSide.Revision ].Editors[ "second.xhtml" ] ) && editor.Text == draft && editor is { SelectionStart: 12, SelectionLength: 4 } && Math.Abs( editor.TextArea.TextView.ScrollOffset.Y - offset ) < 4 && other is { Draft: "<invalid", Modified: true } && studio.State.Scope == sourceScope && studio.State.Flow == flow && Preserved( book, baseline ) );
        Pump( studio.OpenDocumentTabAsync( new( BookSide.Revision, css ) ) );
        Assert.True( !studio.Views[ BookSide.Revision ].Editors[ css ].IsReadOnly && studio.Views[ BookSide.Revision ].Editors[ css ].SelectionStart == 7 && studio.Views[ BookSide.Revision ].Editors[ css ].SelectionLength == 3 && studio.State.ViewFor( BookSide.Revision, css ).Selection == cssSelection );
        Pump( studio.OpenDocumentTabAsync( new( BookSide.Revision, "second.xhtml" ) ) );
        Assert.True( studio.Views[ BookSide.Revision ].Editors[ "second.xhtml" ].Text == draft && studio.Views[ BookSide.Revision ].Editors[ "second.xhtml" ].SelectionStart == 12 && other.Draft == "<invalid" );
    }

    [ AvaloniaFact( DisplayName = "Docking context transactions capture and restore reading once across nested region and visibility changes" ) ]
    public void DockingTransactionsRestoreReadingOnce()
    {
        var studio = OpenRevision( NavigationBook() );
        Execute( studio, "view-code" );
        var editor = studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ];
        editor.Select( 12, 4 );
        var before = editor.Text;
        var changing = 0;
        var changed = 0;
        studio.ToolDock!.LayoutChanging += () => changing ++;
        studio.ToolDock.LayoutMutationCompleted += () => changed ++;
        using ( studio.ToolDock.BeginLayoutChange() )
        {
            studio.ToolDock.Dock( "find", DockRegion.Left );
            studio.ToolDock.Float( "validation" );
            studio.ToolDock.Pin( "find", true );
        }
        Assert.True( changing == 1 && changed == 1 && ReferenceEquals( editor, studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ] ) && editor.Text == before && editor is { SelectionStart: 12, SelectionLength: 4 } );
    }

    [ AvaloniaFact( DisplayName = "A docking transaction that runs a nested synchronization still restores the reading and selection it captured" ) ]
    public void NestedSynchronizationKeepsDockingRestore()
    {
        var ( studio, _, _ ) = OpenNavigationBooks();
        Execute( studio, "sync-manual", "sync-books", "view-code" );
        var editor = studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ];
        editor.TextArea.Focus();
        editor.Select( 12, 4 );
        Dispatcher.UIThread.RunJobs();
        var reading = studio.State.ViewFor( BookSide.Revision, "book.xhtml" ).Reading;
        using ( studio.ToolDock!.BeginLayoutChange() )
        {
            studio.ToolDock.Dock( "find", DockRegion.Left );
            Execute( studio, "sync-now" );
            studio.ToolDock.Float( "validation" );
            studio.UpdateLayout();
        }

        var restored = studio.State.ViewFor( BookSide.Revision, "book.xhtml" ).Reading;
        Assert.True( ReferenceEquals( editor, studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ] ) && editor is { SelectionStart: 12, SelectionLength: 4 }
            && restored == reading,
            $"The nested synchronization ended the docking restore: {editor.SelectionStart}+{editor.SelectionLength}, {reading} → {restored}" );
    }

    // #647, #412 and #429: a smaller edition must round-trip a saved tab between two installed
    // panes and a floating pane without constructing either. A deliberate selection supersedes the fallback.
    [ AvaloniaFact( DisplayName = "Absent dock panels retain saved placement and selection across editions" ) ]
    public void AbsentDockPanelsRetainSavedPlacement()
    {
        var original = new WorkspaceDockingState
        {
            Panes =
            {
                [ "source" ] = new()
                {
                    Region = ToolDockRegion.Left,
                    Order = 1,
                    Pinned = true
                },
                [ "book" ] = new()
                {
                    Region = ToolDockRegion.Left,
                    Order = 2
                },
                [ "history" ] = new()
                {
                    Region = ToolDockRegion.Right,
                    Floating = true,
                    Bounds = new()
                    {
                        Width = 710,
                        Height = 490
                    }
                }
            },
            Selected =
            {
                [ ToolDockRegion.Left ] = "source"
            }
        };

        var owner = Track( new Window() );
        var root = new Grid();
        owner.Content = root;
        var reduced = DockTools( owner, root, ( "changes", ControlsText.Changes, new TextBox() ), ( "book", ControlsText.Contents, new TextBox() ) );
        owner.Show();
        reduced.RestoreProjectState( original );
        Assert.True( !reduced.PaneIds.Contains( "source" ) && !reduced.PaneIds.Contains( "history" ) );
        Assert.Equal( 2, reduced.Count( DockRegion.Left ) );
        var saved = reduced.CaptureProjectState();
        Assert.Equal( "source", saved.Selected[ ToolDockRegion.Left ] );
        Assert.True( saved.Panes[ "source" ] is { Region: ToolDockRegion.Left, Order: 1, Hidden: false, Pinned: true } );
        Assert.Equal( 2, saved.Panes[ "book" ].Order );
        Assert.True( saved.Panes[ "history" ] is { Floating: true, Region: ToolDockRegion.Right, Bounds.Width: 710, Bounds.Height: 490 } );

        var choice = reduced.IsSelected( "book" ) ? "changes" : "book";
        reduced.Show( choice );
        Assert.True( reduced.CaptureProjectState().Selected[ ToolDockRegion.Left ] == choice );
        reduced.RestoreProjectState( null );
        Assert.True( reduced.CaptureProjectState().Panes[ "source" ].Hidden );
        owner.Close();

        var full = OpenStudio();
        var restored = full.ToolDock!;
        restored.RestoreProjectState( saved );
        Assert.True( restored.IsSelected( "source" ) && restored.IsPinned( "source" ) );
        Assert.True( restored.IsFloating( "history" ) );
    }

    [ AvaloniaFact( DisplayName = "Project and saved workspace layouts restore dock groups hidden pins and floating bounds with retained control instances" ) ]
    public void SavedLayoutsRestoreDockingState()
    {
        var studio = OpenBooks( NavigationBook(), NavigationBook() );
        Execute( studio, "current-html", "view-code" );
        var find = Find<TextBox>( studio, "StudioFind" );
        var original = Snapshot( studio.Session.Project.Before! );
        Pump( studio.ChangeToolDockAsync( "left", "validation" ) );
        Pump( studio.ChangeToolDockAsync( "pin", "validation" ) );
        Pump( studio.ChangeToolDockAsync( "hide", "inspector" ) );
        Pump( studio.ChangeToolDockAsync( "float", "find" ) );
        var floating = studio.ToolDock!.FloatingWindow( "find" )!;
        floating.Position = new( 110, 90 );
        floating.Width = 610;
        floating.Height = 410;
        studio.UpdateLayout();
        Execute( studio, "layout-save" );
        var path = Path.Combine( TempDirectory, "project-docking-state.bookproof" );
        Pump( studio.SaveProjectToAsync( path ) );
        Execute( studio, "layout-reset" );
        Assert.True( !studio.ToolDock.IsFloating( "find" ) && !studio.ToolDock.IsHidden( "inspector" ) && studio.ToolDock.RegionFor( "validation" ) == DockRegion.Bottom );
        Execute( studio, "layout-compare" );
        Assert.True( studio.ToolDock.IsFloating( "find" ) && studio.ToolDock.IsHidden( "inspector" ) && studio.ToolDock.IsPinned( "validation" ) && studio.ToolDock.RegionFor( "validation" ) == DockRegion.Left && ReferenceEquals( find, studio.FindControl<TextBox>( "StudioFind" ) ) );
        studio.CloseTestSession();
        var reopened = OpenStudio( "edit" );
        Pump( reopened.LoadProjectLiveAsync( path ) );
        Assert.True( reopened.ToolDock!.IsFloating( "find" ) && reopened.ToolDock.IsHidden( "inspector" ) && reopened.ToolDock.IsPinned( "validation" ) && reopened.ToolDock.RegionFor( "validation" ) == DockRegion.Left && reopened.State.LayoutPresets[ WorkspaceLayoutKind.Compare ].Docking is not null && original.All( r => reopened.Session.Project.Before!.Resources[ r.Key ].SequenceEqual( r.Value ) ) );
        var restored = reopened.ToolDock.FloatingWindow( "find" )!;
        Assert.True( restored is { Width: <= 610, Height: <= 410, Position: { X: >= 0, Y: >= 0 } } );
    }

    // #709, "keyboard-only operation". The divider stayed a stop of the Tab key, without a height, after the last tool below the document had moved away.
    [ AvaloniaFact( DisplayName = "The divider above the bottom tools leaves and returns with them" ) ]
    public void BottomDividerFollowsTheTools()
    {
        var studio = OpenRevision( NavigationBook() );
        Execute( studio, "focus-find" );
        var document = ( Grid ) studio.DocumentHost.Content!;
        var divider = document.Children.OfType<GridSplitter>().Single( splitter => Grid.GetRow( splitter ) == StudioWindow.DocumentToolDividerRow );
        Assert.True( divider.IsVisible );
        var dock = studio.ToolDock!;
        var tools = dock.PaneIds.Where( pane => dock.RegionFor( pane ) == DockRegion.Bottom ).ToArray();
        foreach ( var tool in tools )
        {
            Pump( studio.ChangeToolDockAsync( "right", tool ) );
        }
        Assert.False( studio.BottomHost.IsVisible );
        Assert.False( divider.IsVisible );

        Pump( studio.ChangeToolDockAsync( "bottom", "find" ) );
        Assert.True( studio.BottomHost.IsVisible );
        Assert.True( divider.IsVisible );
    }

    [ AvaloniaFact( DisplayName = "Floating tools fit new monitor work areas and retain source data while multiple tool returns preserve logical group order" ) ]
    public void FloatingToolsFitNewMonitorWorkAreas()
    {
        var studio = OpenBooks( NavigationBook(), NavigationBook() );
        Execute( studio, "view-code" );
        var source = studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ];
        source.Text += "<!-- monitor layout keeps draft -->";
        var draft = source.Text;
        var tabs = Find<TabControl>( studio, "StudioToolTabs" );
        var order = ToolTabOrder( tabs );
        Pump( studio.ChangeToolDockAsync( "float", "find" ) );
        Pump( studio.ChangeToolDockAsync( "float", "validation" ) );
        var find = studio.ToolDock!.FloatingWindow( "find" )!;
        var validation = studio.ToolDock.FloatingWindow( "validation" )!;
        find.Position = new( 50000, - 50000 );
        studio.ToolDock.EnsureFloatingReachable( [ new( 0, 0, 800, 600 ) ] );
        Assert.True( find.Position.X is >= 0 and < 800 && find.Position.Y is >= 0 and < 600 && find is { Width: <= 800, Height: <= 600 } && source.Text == draft );
        find.Close();
        validation.Close();
        Dispatcher.UIThread.RunJobs();
        Assert.True( tabs.Items.OfType<TabItem>().Select( tab => tab.Tag as string ).SequenceEqual( order ) && source.Text == draft && ReferenceEquals( source, studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ] ) );
    }

    [ AvaloniaFact( DisplayName = "Closing floating production tools returns them to their original group slot once and retains live controls and draft selection" ) ]
    public void ClosingFloatingProductionToolsReturnsThem()
    {
        var studio = OpenBooks( NavigationBook(), NavigationBook() );
        Execute( studio, "current-html", "view-code" );
        var editor = studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ];
        editor.Text += "<!-- float close keeps draft -->";
        editor.Select( 12, 4 );
        var draft = editor.Text;
        var tabs = Find<TabControl>( studio, "StudioToolTabs" );
        var order = ToolTabOrder( tabs );
        var find = Find<TextBox>( studio, "StudioFind" );
        for ( var attempt = 0; attempt < 3; attempt ++ )
        {
            Execute( studio, "tool:float:find" );
            var window = studio.ToolDock!.FloatingWindow( "find" )!;
            Execute( studio, "tool:float:find" );
            Assert.True( ReferenceEquals( window, studio.ToolDock.FloatingWindow( "find" ) ) );
            window.Close();
            Dispatcher.UIThread.RunJobs();
            Assert.True( !studio.ToolDock.IsFloating( "find" ) && tabs.Items.OfType<TabItem>().Select( tab => tab.Tag as string ).SequenceEqual( order ) && ReferenceEquals( find, studio.FindControl<TextBox>( "StudioFind" ) ) && editor.Text == draft && editor is { SelectionStart: 12, SelectionLength: 4 } );
        }
    }

    // #623 ("drag floating window/tab back to strip redocks with focus, geometry and session preserved"), for the window of a panel as for that of a document: its name is the handle, and what the
    // window covers is no target.
    [ AvaloniaFact( DisplayName = "A floating panel is dragged by its name back to a side of the workspace, and a drop beside the workspace or under its own window leaves it floating" ) ]
    public void FloatingPanelReturnsByDrag()
    {
        var studio = OpenBooks( NavigationBook(), NavigationBook() );
        var dock = studio.ToolDock!;
        var find = Find<TextBox>( studio, "StudioFind" );
        Execute( studio, "tool:float:find" );
        var window = dock.FloatingWindow( "find" )!;
        PlaceWindow( window, studio.PointToScreen( new( 60, studio.Bounds.Height / 2 ) ) );
        var name = window.GetVisualDescendants().OfType<TextBlock>().First( text => text.Classes.Contains( StudioClasses.DockTitle ) );
        var covered = window.PointToScreen( new( window.Bounds.Width - 10, window.Bounds.Height - 10 ) );
        var outside = studio.PointToScreen( new( studio.Bounds.Width + 100, 300 ) );
        foreach ( var aside in new[] { covered, outside } )
        {
            Drag( window, name, aside, () => Assert.Null( dock.DropPreviewRegion ) );
            Assert.True( ReferenceEquals( window, dock.FloatingWindow( "find" ) ), $"A drop at {aside} took the panel out of its window" );
        }

        var stood = window.CaptureBounds();
        Drag( window,
            name,
            studio.PointToScreen( new( studio.Bounds.Width - 30, studio.Bounds.Height / 2 ) ),
            () => Assert.Equal( DockRegion.Right, dock.DropPreviewRegion ) );
        Assert.True( !dock.IsFloating( "find" ) && dock.RegionFor( "find" ) == DockRegion.Right && ReferenceEquals( find, studio.FindControl<TextBox>( "StudioFind" ) ), "The panel did not return to the side" );
        Execute( studio, "tool:float:find" );
        StandsAt( stood, dock.FloatingWindow( "find" )! );
    }

    /// <summary>Gives a window its smallest size at a place of the screen.</summary>
    private static void PlaceWindow( Window window, PixelPoint place )
    {
        ( window.Width, window.Height, window.Position ) = ( window.MinWidth, window.MinHeight, place );
        Dispatcher.UIThread.RunJobs();
    }

    private static void StandsAt( FloatingToolBounds expected, FloatingToolWindow window )
    {
        Dispatcher.UIThread.RunJobs();
        var actual = window.CaptureBounds();
        Assert.Equal( ( expected.X, expected.Y, expected.Width, expected.Height ), ( actual.X, actual.Y, actual.Width, actual.Height ) );
    }

    /// <summary>Drags something in a window by its middle to a place of the screen.</summary>
    private static void Drag( Window window, Control handle, PixelPoint place, Action over )
    {
        var to = window.PointToClient( place );
        window.MouseDown( handle.TranslatePoint( new( handle.Bounds.Width / 2, handle.Bounds.Height / 2 ), window )!.Value, MouseButton.Left );
        window.MouseMove( to );
        Dispatcher.UIThread.RunJobs();
        over();
        window.MouseUp( to, MouseButton.Left );
        Dispatcher.UIThread.RunJobs();
    }

    // #646, #632 and #604: tool menu and palette dispatch only installed pane/action pairs.
    // A valid-looking prefix must never claim an absent tool or a misspelled action.
    [ AvaloniaFact( DisplayName = "Dock menu entries resolve the same exact commands as search in a reduced edition" ) ]
    public void DockMenuEntriesResolveSameExactCommands()
    {
        var studio = OpenComposedStudio( services =>
            services.Remove( services.Single( item => item.ImplementationInstance is PanelDefinition { Id: "source" } ) ) );
        Assert.False( studio.HandlesCommand( "tool:show:source" ) );
        Assert.False( studio.HandlesCommand( "tool:show:unknown" ) );
        Assert.False( studio.HandlesCommand( "tool:unknown:find" ) );
        Assert.False( studio.HandlesCommand( "tool:show:find:other" ) );

        Execute( studio, "tool-docking" );
        var menu = studio.Commands[ "tool-docking" ].Append( studio.GlobalStatus )
            .Select( control => control.ContextMenu )
            .Single( candidate => candidate?.IsOpen == true )!;
        var items = menu.Items.OfType<MenuItem>().SelectMany( parent => parent.Items.OfType<MenuItem>() ).ToArray();
        var commands = items.Select( item => ( string ) item.Tag! ).ToHashSet( StringComparer.Ordinal );
        Assert.True( commands.Count == items.Length && commands.All( studio.HandlesCommand ) );
        Assert.True( commands.All( id => studio.SearchCommandsFor( id ).Any( match => match.Id == id ) ) );
        Assert.True( studio.SearchCommandsFor( "tool:show:source" ).All( match => match.Id != "tool:show:source" ) );
        var move = items.Single( item => Equals( item.Tag, "tool:right:find" ) );
        move.RaiseEvent( new RoutedEventArgs( MenuItem.ClickEvent ) );
        PumpCommand( studio );
        Assert.Equal( DockRegion.Right, studio.ToolDock!.RegionFor( "find" ) );
        Assert.True( studio.GlobalStatus.Text == UiText.Format( ShellText.Panel, ShellText.FindInEPUB, ShellText.DockRight ) );
        menu.Close();
    }

    // #63 (the core workflows with the mouse and the keyboard), #651 (the header of a side region offers the options of its panel): the button
    // opened the menu of the panel's tab at itself. The library refuses a control that the menu does not belong to, and the refusal ended the
    // program on every click. Found in the window system; until now no check pressed the button.
    [ AvaloniaFact( DisplayName = "The options of a side panel's header open its docking menu under the button, and the menu pins, moves and floats the panel" ) ]
    public void DockHeaderOptions()
    {
        var studio = OpenRevision( NavigationBook() );
        var dock = studio.ToolDock!;
        Execute( studio, "focus-book" );
        var left = dock.SelectedId( DockRegion.Left )!;
        var pinned = dock.IsPinned( left );

        Choose( DockRegion.Left, ShellText.PinPanel );
        Assert.True( dock.IsPinned( left ) != pinned, "The options did not change the pin of the panel" );
        Assert.True( Entry( DockRegion.Left, ShellText.PinPanel ).IsChecked != pinned, "The options did not show the pin that they had changed" );
        Choose( DockRegion.Left, ShellText.DockRight );
        Assert.True( dock.RegionFor( left ) == DockRegion.Right && dock.SelectedId( DockRegion.Right ) == left, "The options did not move the panel" );
        Choose( DockRegion.Right, ShellText.FloatInSeparateWindow );
        Assert.True( dock.IsFloating( left ) && dock.SelectedId( DockRegion.Right ) == "inspector", "The options did not float the panel" );
        Choose( DockRegion.Right, ShellText.HidePanel );
        Assert.True( dock.IsHidden( "inspector" ), "The options did not follow the panel that the region shows" );
        return;

        void Choose( DockRegion region, string entry )
        {
            Entry( region, entry ).RaiseEvent( new RoutedEventArgs( MenuItem.ClickEvent ) );
            Dispatcher.UIThread.RunJobs();
        }

        // Opens the menu with the button, takes one of its entries and closes it, so that the button is left without a menu of its own.
        MenuItem Entry( DockRegion region, string entry )
        {
            var options = Find<Grid>( studio, $"Studio{region}DockHeader" ).GetVisualDescendants().OfType<Button>()
                .Single( button => AutomationProperties.GetName( button ) == ShellText.PanelOptions );
            options.RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
            Dispatcher.UIThread.RunJobs();
            var menu = options.ContextMenu;
            Assert.True( menu is { IsOpen: true }, $"The options of the {region} header did not open" );
            menu.Close();
            Dispatcher.UIThread.RunJobs();
            Assert.Null( options.ContextMenu );
            return menu.Items.OfType<MenuItem>().Single( item => item.Header as string == entry );
        }
    }

    // #63, #604: Search Everywhere runs a command whose button stands on a ribbon tab that is not shown. The menu opens under the application
    // button then; the library refused that control as long as the menu belonged to the hidden button.
    [ AvaloniaFact( DisplayName = "A command with a menu opens it under the application button while its own button stands on another ribbon tab" ) ]
    public void CommandMenuOfHiddenTab()
    {
        var studio = OpenRevision( NavigationBook() );
        studio.SelectParagraph( studio.Session.Open( BookSide.Revision, "book.xhtml" ), 1 );
        var application = Find<Button>( studio, "StudioApplicationMenu" );
        SelectRibbonPage( studio, StudioRibbonTab.Format );
        var button = studio.Commands[ "line-spacing" ].OfType<Button>().First( candidate => candidate.IsEffectivelyVisible );
        Open( button );

        SelectRibbonPage( studio, StudioRibbonTab.View );
        Open( application );
        Assert.Null( application.ContextMenu );

        SelectRibbonPage( studio, StudioRibbonTab.Format );
        Open( button );
        return;

        void Open( Button place )
        {
            Execute( studio, "line-spacing" );
            Dispatcher.UIThread.RunJobs();
            Assert.True( place.ContextMenu is { IsOpen: true, ItemCount: > 1 }, $"The menu did not open at {AutomationProperties.GetName( place )}: {studio.GlobalStatus.Text}" );
            place.ContextMenu.Close();
            Dispatcher.UIThread.RunJobs();
        }
    }

    [ AvaloniaFact( DisplayName = "Canceled owner closing keeps floating tool redocking active and search exposes every pane action without pointer dragging" ) ]
    public void CanceledOwnerClosingKeepsFloatingToolRedockingActive()
    {
        var studio = OpenRevision( NavigationBook() );
        var buffer = AppendToDraft( studio, "book.xhtml", "<!-- canceled owner close -->" );
        studio.Answers.Unsaved = () => Task.FromResult( ConfirmationChoice.Cancel );
        foreach ( var action in new[]
        {
            "show",
            "left",
            "right",
            "bottom",
            "float",
            "pin",
            "hide"
        } )
        {
            Assert.Contains( studio.SearchCommandsFor( action + " find" ), match => match.Id == "tool:" + action + ":find" );
        }

        Execute( studio, "tool:float:find" );
        var window = studio.ToolDock!.FloatingWindow( "find" )!;
        studio.Close();
        Dispatcher.UIThread.RunJobs();
        Assert.True( studio.IsVisible && window.IsVisible && buffer.Modified );
        window.Close();
        Dispatcher.UIThread.RunJobs();
        Assert.True( !studio.ToolDock.IsFloating( "find" ) && !studio.ToolDock.IsHidden( "find" ) && buffer.Modified );
        Execute( studio, "tool:right:find" );
        Assert.Equal( DockRegion.Right, studio.ToolDock.RegionFor( "find" ) );
        Execute( studio, "tool:hide:find" );
        Assert.True( studio.ToolDock.IsHidden( "find" ) );
        Execute( studio, "tool:show:find" );
        Assert.False( studio.ToolDock.IsHidden( "find" ) );
    }

    [ AvaloniaFact( DisplayName = "Docked hidden and floating Find keeps live draft search controls and result navigation connected" ) ]
    public void FindStaysConnectedWhereverItIsDocked()
    {
        var ( studio, original, bytes ) = OpenNavigationBooks();
        Execute( studio, "current-html", "view-code" );
        var ( buffer, _ ) = ArrangeCodeDraft( studio, "book.xhtml", "<!-- unique-floating-needle -->" );
        var field = Find<TextBox>( studio, "StudioFind" );
        var results = Find<ListBox>( studio, "StudioFindResults" );
        Pump( studio.ChangeToolDockAsync( "left", "find" ) );
        RunFind( studio, "unique-floating-needle", 0 );
        Assert.True( results.ItemCount == 1 && ReferenceEquals( field, studio.FindControl<TextBox>( "StudioFind" ) ) );
        Pump( studio.ChangeToolDockAsync( "float", "find" ) );
        field.Text = "judgement";
        Dispatcher.UIThread.RunJobs();
        Pump( studio.WhenIdleAsync() );
        Assert.True( results.ItemCount > 0 && studio.ToolDock!.FloatingWindow( "find" )!.GetVisualDescendants().Contains( field ) );
        field.Text = "new-hidden-needle";
        Dispatcher.UIThread.RunJobs();
        Pump( studio.WhenIdleAsync() );
        Pump( studio.ChangeToolDockAsync( "hide", "find" ) );
        studio.Session.UpdateDraft( buffer, buffer.Draft + "<!-- new-hidden-needle -->" );
        Execute( studio, "focus-find" );
        Pump( studio.WhenIdleAsync() );
        Assert.True( results.ItemCount == 1 && buffer.Modified && buffer.Draft.Contains( "unique-floating-needle" ) && Preserved( original, bytes ),
            $"Hidden Find result count {results.ItemCount}, {studio.State.ActiveSide}/{studio.State.ActivePath}, status={Find<TextBlock>( studio, "StudioFindStatus" ).Text}" );
    }

    [ AvaloniaFact( DisplayName = "Visible floating Find refreshes after project replacement with identical paths and unchanged session version" ) ]
    public void VisibleFloatingFindRefreshes()
    {
        var first = NavigationBook();
        var second = NavigationBook();
        Pump( first.ReplaceDocumentSourceAsync( "book.xhtml", first.GetDocumentSource( "book.xhtml" ).Replace( "judgement", "first-project-needle" ) ) );
        var paths = new[]
        {
            Path.Combine( TempDirectory, "find-first-project.bookproof" ),
            Path.Combine( TempDirectory, "find-second-project.bookproof" )
        };
        for ( var index = 0; index < paths.Length; index ++ )
        {
            var project = new ReviewProject
            {
                After = index == 0 ? first : second,
                Workspace = new()
                {
                    Mode = WorkMode.Edit,
                    Editor = EditorView.Code,
                    ActiveSide = BookSide.Revision,
                    ActivePath = "book.xhtml",
                    Docking = WorkspaceDockingState.Normalize( null )
                }
            };
            project.Workspace.Docking.Panes[ "find" ].Floating = true;
            Pump( project.SaveAsync( paths[ index ] ) );
        }
        var studio = OpenStudio( "edit" );
        Pump( studio.LoadProjectLiveAsync( paths[ 0 ] ) );
        RunFind( studio, "first-project-needle", 0 );
        var list = Find<ListBox>( studio, "StudioFindResults" );
        Assert.True( list.ItemCount > 0 );
        // #651. A maximized editor must not keep the first project's panel sizes in the next one.
        Execute( studio, "maximize-editor" );
        Assert.True( studio.EditorMaximized );
        var version = studio.Session.ChangeVersion;
        Pump( studio.LoadProjectLiveAsync( paths[ 1 ], confirmReplacement: true ) );
        Assert.False( studio.EditorMaximized );
        Pump( studio.WhenIdleAsync() );
        Assert.True( studio.Session.ChangeVersion == version && studio.ToolDock!.IsFloating( "find" ) && list.ItemCount == 0 );
    }

    [ AvaloniaFact( DisplayName = "Floating validation remains connected to profile findings and command shortcuts across project writes" ) ]
    public void FloatingValidationRemainsConnectedToProfileFindings()
    {
        var studio = OpenBooks( NavigationBook(), NavigationBook() );
        Execute( studio, "validation" );
        var problems = Find<ListBox>( studio, "StudioProblems" );
        var content = studio.ToolDock!.ContentFor( "validation" );
        Pump( studio.ChangeToolDockAsync( "float", "validation" ) );
        ChangeProfile( studio, profile => profile with
        {
            AllowedElements = Without( profile.AllowedElements, "p" )
        } );
        Execute( studio, "validation" );
        Assert.True( problems.ItemCount > 0 && ReferenceEquals( content, studio.ToolDock.ContentFor( "validation" ) ) );
        var path = Path.Combine( TempDirectory, "floating-shortcut-save.bookproof" );
        Pump( studio.SaveProjectToAsync( path ) );
        AppendToDraft( studio, "book.xhtml", "<!-- floating shortcut save -->" );
        var window = studio.ToolDock.FloatingWindow( "validation" )!;
        window.KeyPress( Key.S, CommandKey, PhysicalKey.S, "s" );
        window.KeyRelease( Key.S, CommandKey, PhysicalKey.S, "s" );
        Pump( studio.WhenIdleAsync() );
        var reading = ReviewProject.LoadAsync( path );
        Pump( reading );
        Assert.True( reading.GetAwaiter().GetResult().After!.GetDocumentSource( "book.xhtml" ).Contains( "floating shortcut save" ) && window is { IsVisible: true, IsEnabled: true } && ReferenceEquals( content, studio.ToolDock.ContentFor( "validation" ) ) );
    }

    // Since the import commit 5c2a070c9, moved to xUnit by 227165f83 (#667): a panel in its own window belongs to the workspace that a save captures. While the save runs, the window takes no
    // input, and neither a dock command nor closing the window changes the layout.
    [ AvaloniaFact( DisplayName = "Floating tool file-write locks block layout mutations and redocking close until the snapshot finishes" ) ]
    public void FloatingToolFileWriteLocksBlockLayoutMutations()
    {
        var studio = OpenRevision( NavigationBook() );
        Pump( studio.ChangeToolDockAsync( "float", "find" ) );
        var window = studio.ToolDock!.FloatingWindow( "find" )!;
        var gate = studio.Files.HoldSaves();
        var task = studio.SaveProjectToAsync( Path.Combine( TempDirectory, "floating-input-lock.bookproof" ) );
        Assert.False( window.IsEnabled );
        Pump( studio.ChangeToolDockAsync( "hide", "find" ) );
        window.Close();
        Assert.True( window.IsVisible && studio.ToolDock.IsFloating( "find" ) );
        gate.SetResult();
        Pump( task );
        Assert.True( window is { IsEnabled: true, IsVisible: true } && studio.ToolDock.IsFloating( "find" ) );
    }

    [ AvaloniaFact( DisplayName = "Production tool docking moves real panes keeps content instances and supports hiding pinning and floating without changing drafts" ) ]
    public void ToolDockingMovesRealPanes()
    {
        var studio = OpenBooks( NavigationBook(), NavigationBook() );
        Execute( studio, "current-html", "view-code" );
        var source = studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ];
        source.Text += "<!-- retained during docking -->";
        source.Select( 16, 4 );
        var draft = source.Text;
        var find = Find<TextBox>( studio, "StudioFind" );
        var tree = Find<TreeView>( studio, "StudioBookTree" );
        var correction = Find<TextBox>( studio, "StudioAfterChange" );
        Pump( studio.ChangeToolDockAsync( "left", "find" ) );
        Execute( studio, "focus-find" );
        Assert.True( studio.ToolDock!.RegionFor( "find" ) == DockRegion.Left && ReferenceEquals( find, studio.FindControl<TextBox>( "StudioFind" ) ) && find.IsFocused && ReferenceEquals( source, studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ] ) );
        Pump( studio.ChangeToolDockAsync( "right", "book" ) );
        Pump( studio.ChangeToolDockAsync( "pin", "book" ) );
        Assert.True( studio.ToolDock.IsPinned( "book" ) && studio.State.InspectorPinned && ReferenceEquals( tree, studio.FindControl<TreeView>( "StudioBookTree" ) ) );
        Pump( studio.ChangeToolDockAsync( "float", "correction" ) );
        var floating = studio.ToolDock.FloatingWindow( "correction" )!;
        Assert.True( floating.IsVisible && floating.Classes.Contains( "studio" ) && floating.GetVisualDescendants().Contains( correction ) );
        Pump( studio.ChangeToolDockAsync( "hide", "correction" ) );
        Assert.True( studio.ToolDock.IsHidden( "correction" ) );
        Execute( studio, "focus-correction" );
        Assert.True( !studio.ToolDock.IsHidden( "correction" ) && ReferenceEquals( correction, studio.FindControl<TextBox>( "StudioAfterChange" ) ) && studio.Session.Open( BookSide.Revision, "book.xhtml" ).Draft == draft && RevisionBookSelectionIs( studio, 16, 4 ) );
    }

    [ AvaloniaFact( DisplayName = "Production tool docking preserves default hierarchy and reveals hidden panes by their stable identities after region changes" ) ]
    public void ProductionToolDockingPreservesDefaultHierarchy()
    {
        var studio = OpenRevision( NavigationBook() );
        Assert.True( studio.ToolDock is not null && studio.ToolDock.Count( DockRegion.Left ) == 2 && studio.ToolDock.RegionFor( "inspector" ) == DockRegion.Right );
        var inspector = Find<TabControl>( studio, "StudioInspectorTabs" );
        var dock = studio.ToolDock!;
        foreach ( var id in new[]
        {
            "changes",
            "book",
            "inspector",
            "validation",
            "find",
            "pdf-alignment"
        } )
        {
            Pump( studio.ChangeToolDockAsync( "hide", id ) );
            Assert.True( dock.IsHidden( id ) );
            Pump( studio.ExecuteAsync( "focus-" + id ) );
            Assert.False( dock.IsHidden( id ) );
        }
        Pump( studio.ChangeToolDockAsync( "bottom", "inspector" ) );
        Execute( studio, "focus-inspector" );
        Assert.True( ReferenceEquals( inspector, studio.FindControl<TabControl>( "StudioInspectorTabs" ) ) && dock.IsSelected( "inspector" ) );
    }

    [ AvaloniaFact( DisplayName = "Document tab reordering retains source editor identity selection focus and all valid or invalid drafts" ) ]
    public void DocumentTabReorderingKeepsEditorState()
    {
        var studio = OpenStudio( "edit" );
        var ( book, bytes ) = LoadSnapshot( studio, BookSide.Revision, NavigationBook() );
        var originalTabs = studio.DocumentTabs.Items.OfType<TabItem>().ToArray();
        Execute( studio, "current-html", "view-code" );
        Assert.True( studio.DocumentTabs.Items.OfType<TabItem>().SequenceEqual( originalTabs ) );
        var source = studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ];

        source.Text += "<!-- reorder draft -->";
        source.Select( 18, 4 );
        source.TextArea.Focus();
        var sibling = WriteDraft( studio, "second.xhtml", "<invalid" );
        var draft = source.Text;
        var prompts = 0;
        studio.Answers.CloseDocument = _ =>
                {
                    prompts ++;
                    return Task.FromResult( ConfirmationChoice.Cancel );
                };
        Pump( studio.MoveDocumentTabAsync( new( BookSide.Revision, "book.xhtml" ), 1 ) );
        Assert.True( studio.DocumentTabs.Items.OfType<TabItem>().SequenceEqual( originalTabs.Reverse() ) );
        CheckOrder( "second.xhtml", "book.xhtml" );
        Assert.True( source is { SelectionStart: 18, SelectionLength: 4, IsKeyboardFocusWithin: true } && source.Text == draft && sibling.Draft == "<invalid" && prompts == 0 );
        studio.KeyPress( Key.PageUp, CommandKey | RawInputModifiers.Shift, PhysicalKey.PageUp, null );
        studio.KeyRelease( Key.PageUp, CommandKey | RawInputModifiers.Shift, PhysicalKey.PageUp, null );
        Pump( studio.WhenIdleAsync() );
        CheckOrder( "book.xhtml", "second.xhtml" );
        Assert.True( Preserved( book, bytes ) );
        var tab = studio.DocumentTabs.Items.OfType<TabItem>().First();
        tab.ContextMenu!.Items.OfType<MenuItem>().Single( item => item.Header as string == "Move tab right" ).RaiseEvent( new RoutedEventArgs( MenuItem.ClickEvent ) );
        Pump( studio.WhenIdleAsync() );
        Assert.True( studio.State.OpenDocuments[ BookSide.Revision ][ 1 ] == "book.xhtml" && source.Text == draft && sibling.Draft == "<invalid" );

        return;

        void CheckOrder( string first, string second )
        {
            Assert.True( studio.State.OpenDocuments[ BookSide.Revision ].SequenceEqual( new[] { first, second } ) );
            Assert.True( ReferenceEquals( source, studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ] ) );
        }
    }

    [ AvaloniaFact( DisplayName = "Document tab title dragging changes order without changing the active document or applying content" ) ]
    public void DocumentTabTitleDraggingChangesOrder()
    {
        var studio = OpenRevision( NavigationBook() );
        Execute( studio, "current-html", "view-code" );
        studio.UpdateLayout();
        var first = studio.DocumentTabs.Items.OfType<TabItem>().First();
        var last = studio.DocumentTabs.Items.OfType<TabItem>().Last();
        var title = ( TextBlock ) first.Header!;
        var from = title.TranslatePoint( new( 8, title.Bounds.Height / 2 ), studio )!.Value;
        var to = last.TranslatePoint( new( last.Bounds.Width - 8, last.Bounds.Height / 2 ), studio )!.Value;
        var editor = studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ];
        studio.MouseDown( from, MouseButton.Left );
        studio.MouseMove( to );
        studio.MouseUp( to, MouseButton.Left );
        Pump( studio.WhenIdleAsync() );
        Assert.True( studio.State.OpenDocuments[ BookSide.Revision ].SequenceEqual( new[] { "second.xhtml", "book.xhtml" } ) && studio.State.ActivePath == "book.xhtml" && ReferenceEquals( editor, studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ] ) && !studio.Session.HasDrafts );
    }

    // Introduced by ce1b8628 "Reorder source tabs by drag keyboard and context commands" (no issue cited):
    // reopening a tab restores its cached selection and keeps unrelated drafts, and reordered tab groups persist
    // independently. Issue #501 (TD-54): the view state read before the tab closed was never checked, so it is no
    // longer read. Issue #503 (TD-56): the project round trip calls the shared ReopenProject, so renaming the temp
    // folder member to TempDirectory leaves no copied block.
    [ AvaloniaFact( DisplayName = "Document tab opening restores cached selection keeps unrelated drafts and persists independent reordered groups" ) ]
    public void DocumentTabOpeningRestoresSelection()
    {
        var studio = OpenBooks( NavigationBook(), NavigationBook() );
        Execute( studio, "current-html", "view-code" );
        var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
        studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ].Select( 12, 5 );
        Pump( studio.CloseDocumentTabAsync( new( BookSide.Revision, "book.xhtml" ) ) );
        var sibling = WriteDraft( studio, "second.xhtml", "<invalid" );
        var prompts = 0;
        studio.Answers.CloseDocument = _ =>
                {
                    prompts ++;
                    return Task.FromResult( ConfirmationChoice.Cancel );
                };
        Pump( studio.OpenDocumentTabAsync( new( BookSide.Revision, "book.xhtml" ) ) );
        Assert.True( prompts == 0 && RevisionBookSelectionIs( studio, 12, 5 ) && sibling.Draft == "<invalid" && !buffer.Modified );
        sibling.Discard();
        Pump( studio.ReorderDocumentTabAsync( new( BookSide.Revision, "book.xhtml" ), 0 ) );
        Pump( studio.ReorderDocumentTabAsync( new( BookSide.Original, "second.xhtml" ), 0 ) );
        var revision = studio.State.OpenDocuments[ BookSide.Revision ].ToArray();
        var original = studio.State.OpenDocuments[ BookSide.Original ].ToArray();
        ReopenProject( studio, "reordered-tabs.bookproof" );
        Assert.True( studio.State.OpenDocuments[ BookSide.Revision ].SequenceEqual( revision ) && studio.State.OpenDocuments[ BookSide.Original ].SequenceEqual( original ) );
    }

    // Introduced by ceed3ee5 "Add safe document tab closing and retained empty workspaces" (no issue cited): close
    // controls keep the full source identity and close inactive clean tabs without changing the active draft.
    // Issue #501 (TD-54): the arranged Code editor is not read, so it is a discard.
    [ AvaloniaFact( DisplayName = "Document close controls retain full source identity and close inactive clean tabs without changing the active draft" ) ]
    public void DocumentCloseControlsRetainFullSourceIdentity()
    {
        var ( studio, original, bytes ) = OpenNavigationBooks( "edit" );
        Execute( studio, "mode-edit", "current-html", "view-code" );
        var ( buffer, draft ) = ArrangeCodeDraft( studio, "book.xhtml", "<!-- keep active draft -->", 12, 4 );
        var prompts = 0;
        studio.Answers.CloseDocument = _ =>
                {
                    prompts ++;
                    return Task.FromResult( ConfirmationChoice.Cancel );
                };
        var tab = studio.DocumentTabs.Items.OfType<TabItem>().Single( tab => tab.Tag is DocumentLocation
        {
            Path: "second.xhtml"
        } );
        var close = tab.GetVisualDescendants().OfType<Button>().Single( button => button.Name == "CloseDocumentButton" );
        Assert.True( close.IsVisible && ControlAutomationPeer.CreatePeerForElement( close ).GetName().Contains( "Revision document second.xhtml" ) );
        close.RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
        Pump( studio.WhenIdleAsync() );
        Assert.True( prompts == 0 && studio.State.ActivePath == "book.xhtml" && buffer.Modified && buffer.Draft == draft && RevisionBookSelectionIs( studio, 12, 4 ) && !studio.State.OpenDocuments[ BookSide.Revision ].Contains( "second.xhtml" ) && Preserved( original, bytes ) );
    }

    [ AvaloniaFact( DisplayName = "Document close cancel discard save and failed save preserve unrelated drafts and never remove EPUB resources" ) ]
    public void DocumentClosePreservesUnrelatedDrafts()
    {
        var ( studio, book ) = OpenEditNavigationRevision();
        Execute( studio, "current-html", "view-code" );
        var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
        var baseline = buffer.Draft;
        studio.Session.UpdateDraft( buffer, baseline + "<!-- close choices -->" );
        var sibling = WriteDraft( studio, "second.xhtml", "<invalid" );
        var draft = buffer.Draft;
        studio.Answers.CloseDocument = _ => Task.FromResult( ConfirmationChoice.Cancel );
        Pump( studio.CloseDocumentTabAsync( new( BookSide.Revision, "book.xhtml" ) ) );
        Assert.True( buffer.Draft == draft && studio.State.OpenDocuments[ BookSide.Revision ].Contains( "book.xhtml" ) && sibling.Draft == "<invalid" );
        var saved = Path.Combine( TempDirectory, "tab-close-save.bookproof" );
        sibling.Discard();
        Pump( studio.SaveProjectToAsync( saved ) );
        studio.Session.UpdateDraft( buffer, buffer.Draft + "<!-- save failure stays open -->" );
        studio.Session.UpdateDraft( sibling, "<invalid" );
        CloseRevisionTabAnswering( studio, "book.xhtml", ConfirmationChoice.Save );
        Assert.True( buffer.Modified && studio.State.OpenDocuments[ BookSide.Revision ].Contains( "book.xhtml" ) && sibling.Draft == "<invalid" );
        CloseRevisionTabAnswering( studio, "book.xhtml", ConfirmationChoice.Discard );
        Assert.True( !buffer.Modified && sibling is { Modified: true, Draft: "<invalid" } && book.Resources.ContainsKey( "book.xhtml" ) && !studio.State.OpenDocuments[ BookSide.Revision ].Contains( "book.xhtml" ) );
        sibling.Discard();
        studio.ActivateBookSource( BookSide.Revision, "book.xhtml" );
        Pump( studio.RefreshLiveAsync() );
        Execute( studio, "view-code" );
        studio.Session.UpdateDraft( buffer, buffer.Draft + "<!-- saved before closing -->" );
        studio.Answers.CloseDocument = _ => Task.FromResult( ConfirmationChoice.Save );
        Pump( studio.CloseDocumentTabAsync( new( BookSide.Revision, "book.xhtml" ) ) );
        Assert.True( !studio.Session.HasDrafts && !studio.State.OpenDocuments[ BookSide.Revision ].Contains( "book.xhtml" ) && studio.Session.Project.After!.GetDocumentSource( "book.xhtml" ).Contains( "saved before closing" ) );
        var reading = ReviewProject.LoadAsync( saved );
        Pump( reading );
        Assert.Contains( "saved before closing", reading.GetAwaiter().GetResult().After!.GetDocumentSource( "book.xhtml" ), StringComparison.Ordinal );
    }

    [ AvaloniaFact( DisplayName = "Document close rejects a changed prompt context and supports keyboard closing the last tab without reopening it" ) ]
    public void DocumentCloseRejectsChangedPromptContext()
    {
        var studio = OpenRevision( NavigationBook() );
        Execute( studio, "current-html", "view-code" );
        var buffer = AppendToDraft( studio, "book.xhtml", "<!-- first draft -->" );
        studio.Answers.CloseDocument = _ =>
                {
                    studio.Session.UpdateDraft( buffer, buffer.Draft + "<!-- changed while prompting -->" );
                    return Task.FromResult( ConfirmationChoice.Discard );
                };
        Pump( studio.CloseDocumentTabAsync( new( BookSide.Revision, "book.xhtml" ) ) );
        Assert.True( buffer.Modified && buffer.Draft.Contains( "changed while prompting" ) && studio.State.OpenDocuments[ BookSide.Revision ].Contains( "book.xhtml" ) && studio.GlobalStatus.Text!.Contains( "changed" ) );
        buffer.Discard();
        Pump( studio.CloseDocumentTabAsync( new( BookSide.Revision, "second.xhtml" ) ) );
        var editor = studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ];
        editor.TextArea.Focus();
        PressCloseTab( studio );
        Assert.True( studio.DocumentTabs.Items.Count == 0 && studio.State.ActivePath is null && studio.State.OpenDocuments[ BookSide.Revision ].Count == 0 && studio.Session.Project.After!.Resources.ContainsKey( "book.xhtml" ) && studio.EditorHost.GetVisualDescendants().OfType<TextBlock>().Any( text => text.Text!.Contains( "No document open" ) ) );
        ReopenProject( studio, "closed-document-view.bookproof" );
        Assert.True( studio.DocumentTabs.Items.Count == 0 && studio.State.ActivePath is null );
        studio.ActivateBookSource( BookSide.Revision, "book.xhtml" );
        Pump( studio.RefreshLiveAsync() );
        Assert.True( studio.DocumentTabs.Items.Count == 1 && studio.State.OpenDocuments[ BookSide.Revision ].SequenceEqual( new[] { "book.xhtml" } ) );
    }

    private static DockWorkspace DockTools( Window owner, Grid root, params ( string Id, string Title, Control Content )[] tools )
    {
        root.ColumnDefinitions = new( "*,*" );
        root.RowDefinitions = new( "*,Auto" );
        var left = new TabControl();
        var right = new TabControl();
        var bottom = new TabControl();
        root.Children.Add( left );
        Grid.SetColumn( right, 1 );
        root.Children.Add( right );
        Grid.SetRow( bottom, 1 );
        root.Children.Add( bottom );
        var panes = tools.Select( tool => ( tool.Id, tool.Title, Tab: new TabItem
        {
            Header = tool.Title,
            Content = tool.Content
        }, Region: DockRegion.Left ) ).ToArray();
        foreach ( var pane in panes )
        {
            left.Items.Add( pane.Tab );
        }

        return new( owner, root, new Dictionary<DockRegion, TabControl>
        {
            {
                DockRegion.Left,
                left
            },
            {
                DockRegion.Right,
                right
            },
            {
                DockRegion.Bottom,
                bottom
            }
        }, panes );
    }
}
