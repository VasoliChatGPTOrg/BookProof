using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.Review.Localization;
using Vipl.BookProof.Ribbon;

namespace Vipl.BookProof.App.Tests;

internal sealed partial class GuiSuite
{
    private void Docking()
    {
        Test( "Dock drops choose the tab strip under the pointer or the nearest workspace edge and insert before the next header center",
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
        } );
        Test( "View panel toggles follow each panel's visibility, hide visible panels where they are docked and show hidden ones",
            () =>
        {
            var studio = OpenRevision( Sample( "revision.epub" ) );
            ResizeStudio( studio, 1480 );
            var dock = studio.ToolDock!;
            Check( !studio.Commands.ContainsKey( "focus-changes" ) && studio.FindControl<TextBlock>( "StudioAppearanceStatus" ) is null,
                "The Panels drop-down or the theme name remained in the workspace chrome" );
            Check( studio.InspectorHost.IsVisible && Marked( "inspector" ) && Marked( dock.SelectedId( DockRegion.Left )! ),
                "Visible panels were not marked in the View ribbon" );

            Execute( studio, "toggle-panel:inspector" );
            studio.UpdateLayout();
            Check( !studio.InspectorHost.IsVisible && !Marked( "inspector" ) && dock.RegionFor( "inspector" ) == DockRegion.Right
                && AutomationProperties.GetName( Toggle( "inspector" ) )?.StartsWith( UiText.Show, StringComparison.Ordinal ) == true,
                "Hiding the Inspector did not unmark its toggle or lost its dock region" );
            Execute( studio, "toggle-panel:inspector" );
            studio.UpdateLayout();
            Check( studio.InspectorHost.IsVisible && Marked( "inspector" ) && dock.RegionFor( "inspector" ) == DockRegion.Right, "The Inspector toggle did not show it again" );

            var behind = new[] { "book", "changes" }.Single( pane => dock.SelectedId( DockRegion.Left ) != pane );
            var front = behind == "book" ? "changes" : "book";
            Execute( studio, "toggle-panel:" + behind );
            Check( dock.SelectedId( DockRegion.Left ) == behind && Marked( behind ) && !Marked( front ), "A panel behind another tab was not brought forward" );

            Execute( studio, "toggle-panel:validation" );
            Pump( studio.ChangeToolDockAsync( "float", "validation" ) );
            Check( dock.IsFloating( "validation" ) && Marked( "validation" ), "A floating panel was not marked as visible" );
            Execute( studio, "toggle-panel:validation" );
            Check( dock.IsHidden( "validation" ) && !Marked( "validation" ), "The toggle did not hide the floating panel" );
            return;
            Button Toggle( string pane ) => CommandControls<Button>( studio, "toggle-panel:" + pane, StudioRibbonTab.View ).Single();
            bool Marked( string pane ) => Toggle( pane ).Classes.Contains( "studio-panel-shown" );
        } );
        Test( "Inspector content renders in the single pane dock before and after redocking",
            () =>
        {
            var studio = OpenStudio();
            var dock = studio.ToolDock!;
            var inspector = dock.ContentFor( "inspector" );
            Execute( studio, "focus-inspector" );
            Find<TabControl>( studio, "StudioInspectorTabs" ).SelectedIndex = ( int ) InspectorTab.Css;
            studio.UpdateLayout();
            Check( studio.GetVisualDescendants().Contains( inspector ) && inspector is { IsEffectivelyVisible: true, Bounds.Height: > 0 } );
            var cssPreview = Find<TextBox>( studio, "StudioParagraphCss" );
            Check( cssPreview is { FontSize: 11, MinHeight: 180 } );

            Pump( studio.ChangeToolDockAsync( "float", "inspector" ) );
            var floating = dock.FloatingWindow( "inspector" )!;
            floating.UpdateLayout();
            Check( floating.GetVisualDescendants().Contains( cssPreview ) && cssPreview is { FontSize: 11, MinHeight: 180 } );
            Check( ReferenceEquals( floating.Owner, studio ) && !floating.ShowInTaskbar, "A floating tool window left its workspace or took a taskbar entry" );
            Pump( studio.ChangeToolDockAsync( "right", "inspector" ) );
            studio.UpdateLayout();
            Check( studio.GetVisualDescendants().Contains( inspector ) && inspector is { IsEffectivelyVisible: true, Bounds.Height: > 0 } );
            studio.CloseTestSession();
        } );
        Test( "Docking transactions retain multiple HTML CSS drafts selections zoom and viewport context through direct engine and menu mutations",
            () =>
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
            var css = book.Resources.Keys.Single( path => path.EndsWith( ".css", StringComparison.OrdinalIgnoreCase ) );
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
            var other = studio.Session.Open( BookSide.Revision, "nav.xhtml" );
            studio.Session.UpdateDraft( other, "<invalid" );
            var sourceScope = studio.State.Scope;
            var flow = studio.State.Flow;
            studio.ToolDock!.Dock( "validation", DockRegion.Left );
            studio.ToolDock.Float( "inspector" );
            studio.ToolDock.Dock( "find", DockRegion.Right );
            studio.ToolDock.Pin( "find", true );
            studio.ToolDock.Hide( "inspector" );
            Execute( studio, "focus-inspector" );
            Check( ReferenceEquals( editor, studio.Views[ BookSide.Revision ].Editors[ "second.xhtml" ] ) && editor.Text == draft && editor is { SelectionStart: 12, SelectionLength: 4 } && Math.Abs( editor.TextArea.TextView.ScrollOffset.Y - offset ) < 4 && other is { Draft: "<invalid", Modified: true } && studio.State.Scope == sourceScope && studio.State.Flow == flow && Preserved( book, baseline ) );
            Pump( studio.OpenDocumentTabAsync( new( BookSide.Revision, css ) ) );
            Check( !studio.Views[ BookSide.Revision ].Editors[ css ].IsReadOnly && studio.Views[ BookSide.Revision ].Editors[ css ].SelectionStart == 7 && studio.Views[ BookSide.Revision ].Editors[ css ].SelectionLength == 3 && studio.State.ViewFor( BookSide.Revision, css ).Selection == cssSelection );
            Pump( studio.OpenDocumentTabAsync( new( BookSide.Revision, "second.xhtml" ) ) );
            Check( studio.Views[ BookSide.Revision ].Editors[ "second.xhtml" ].Text == draft && studio.Views[ BookSide.Revision ].Editors[ "second.xhtml" ].SelectionStart == 12 && other.Draft == "<invalid" );
        } );
        Test( "Docking context transactions capture and restore reading once across nested region and visibility changes",
            () =>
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
            Check( changing == 1 && changed == 1 && ReferenceEquals( editor, studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ] ) && editor.Text == before && editor is { SelectionStart: 12, SelectionLength: 4 } );
        } );

        Test( "A docking transaction that runs a nested synchronization still restores the reading and selection it captured",
            () =>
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
            Check( ReferenceEquals( editor, studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ] ) && editor is { SelectionStart: 12, SelectionLength: 4 }
                && restored == reading,
                $"The nested synchronization ended the docking restore: {editor.SelectionStart}+{editor.SelectionLength}, {reading} → {restored}" );
            studio.CloseTestSession();
        } );

        // #647, #412 and #429: a smaller edition must round-trip a saved tab between two installed
        // panes and a floating pane without constructing either. A deliberate selection supersedes the fallback.
        Test( "Absent dock panels retain saved placement and selection across editions",
            () =>
        {
            var original = new WorkspaceDockingState();
            original.Panes[ "source" ] = new()
            {
                Region = ToolDockRegion.Left,
                Order = 1,
                Pinned = true
            };
            original.Panes[ "book" ] = new()
            {
                Region = ToolDockRegion.Left,
                Order = 2
            };
            original.Panes[ "history" ] = new()
            {
                Region = ToolDockRegion.Right,
                Floating = true,
                Bounds = new()
                {
                    Width = 710,
                    Height = 490
                }
            };
            original.Selected[ ToolDockRegion.Left ] = "source";

            var owner = Track( new Window() );
            var root = new Grid();
            owner.Content = root;
            var reduced = DockTools( owner, root, ( "changes", ControlsText.Changes, new TextBox() ), ( "book", UiText.Contents, new TextBox() ) );
            owner.Show();
            reduced.RestoreProjectState( original );
            Check( !reduced.PaneIds.Contains( "source" ) && !reduced.PaneIds.Contains( "history" ) );
            Check( reduced.Count( DockRegion.Left ) == 2 );
            var saved = reduced.CaptureProjectState();
            Check( saved.Selected[ ToolDockRegion.Left ] == "source" );
            Check( saved.Panes[ "source" ] is { Region: ToolDockRegion.Left, Order: 1, Hidden: false, Pinned: true } );
            Check( saved.Panes[ "book" ].Order == 2 );
            Check( saved.Panes[ "history" ] is { Floating: true, Region: ToolDockRegion.Right, Bounds.Width: 710, Bounds.Height: 490 } );

            var choice = reduced.IsSelected( "book" ) ? "changes" : "book";
            reduced.Show( choice );
            Check( reduced.CaptureProjectState().Selected[ ToolDockRegion.Left ] == choice );
            reduced.RestoreProjectState( null );
            Check( reduced.CaptureProjectState().Panes[ "source" ].Hidden );
            owner.Close();

            var full = OpenStudio();
            var restored = full.ToolDock!;
            restored.RestoreProjectState( saved );
            Check( restored.IsSelected( "source" ) && restored.IsPinned( "source" ) );
            Check( restored.IsFloating( "history" ) );
            full.CloseTestSession();
        } );

        Test( "Project and saved workspace layouts restore dock groups hidden pins and floating bounds with retained control instances",
            () =>
        {
            var studio = OpenBooks( NavigationBook(), NavigationBook() );
            Execute( studio, "current-html", "view-code" );
            var find = Find<TextBox>( studio, "StudioFind" );
            var original = studio.Session.Project.Before!.Resources.ToDictionary( r => r.Key, r => r.Value.ToArray() );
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
            Check( !studio.ToolDock.IsFloating( "find" ) && !studio.ToolDock.IsHidden( "inspector" ) && studio.ToolDock.RegionFor( "validation" ) == DockRegion.Bottom );
            Execute( studio, "layout-compare" );
            Check( studio.ToolDock.IsFloating( "find" ) && studio.ToolDock.IsHidden( "inspector" ) && studio.ToolDock.IsPinned( "validation" ) && studio.ToolDock.RegionFor( "validation" ) == DockRegion.Left && ReferenceEquals( find, studio.FindControl<TextBox>( "StudioFind" ) ) );
            studio.CloseTestSession();
            var reopened = OpenStudio( "edit" );
            Pump( reopened.LoadProjectLiveAsync( path ) );
            Check( reopened.ToolDock!.IsFloating( "find" ) && reopened.ToolDock.IsHidden( "inspector" ) && reopened.ToolDock.IsPinned( "validation" ) && reopened.ToolDock.RegionFor( "validation" ) == DockRegion.Left && reopened.State.LayoutPresets[ WorkspaceLayoutKind.Compare ].Docking is not null && original.All( r => reopened.Session.Project.Before!.Resources[ r.Key ].SequenceEqual( r.Value ) ) );
            var restored = reopened.ToolDock.FloatingWindow( "find" )!;
            Check( restored is { Width: <= 610, Height: <= 410, Position: { X: >= 0, Y: >= 0 } } );
            reopened.CloseTestSession();
        } );
        Test( "Floating tools fit new monitor work areas and retain source data while multiple tool returns preserve logical group order",
            () =>
        {
            var studio = OpenBooks( NavigationBook(), NavigationBook() );
            Execute( studio, "view-code" );
            var source = studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ];
            source.Text += "<!-- monitor layout keeps draft -->";
            var draft = source.Text;
            var tabs = Find<TabControl>( studio, "StudioToolTabs" );
            var order = tabs.Items.OfType<TabItem>().Select( tab => tab.Tag as string ).ToArray();
            Pump( studio.ChangeToolDockAsync( "float", "find" ) );
            Pump( studio.ChangeToolDockAsync( "float", "validation" ) );
            var find = studio.ToolDock!.FloatingWindow( "find" )!;
            var validation = studio.ToolDock.FloatingWindow( "validation" )!;
            find.Position = new( 50000, - 50000 );
            studio.ToolDock.EnsureFloatingReachable( [ new( 0, 0, 800, 600 ) ] );
            Check( find.Position.X is >= 0 and < 800 && find.Position.Y is >= 0 and < 600 && find is { Width: <= 800, Height: <= 600 } && source.Text == draft );
            find.Close();
            validation.Close();
            Dispatcher.UIThread.RunJobs();
            Check( tabs.Items.OfType<TabItem>().Select( tab => tab.Tag as string ).SequenceEqual( order ) && source.Text == draft && ReferenceEquals( source, studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ] ) );
        } );

        Test( "Closing floating production tools returns them to their original group slot once and retains live controls and draft selection",
            () =>
        {
            var studio = OpenBooks( NavigationBook(), NavigationBook() );
            Execute( studio, "current-html", "view-code" );
            var editor = studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ];
            editor.Text += "<!-- float close keeps draft -->";
            editor.Select( 12, 4 );
            var draft = editor.Text;
            var tabs = Find<TabControl>( studio, "StudioToolTabs" );
            var order = tabs.Items.OfType<TabItem>().Select( tab => tab.Tag as string ).ToArray();
            var find = Find<TextBox>( studio, "StudioFind" );
            for ( var attempt = 0; attempt < 3; attempt ++ )
            {
                Execute( studio, "tool:float:find" );
                var window = studio.ToolDock!.FloatingWindow( "find" )!;
                Execute( studio, "tool:float:find" );
                Check( ReferenceEquals( window, studio.ToolDock.FloatingWindow( "find" ) ) );
                window.Close();
                Dispatcher.UIThread.RunJobs();
                Check( !studio.ToolDock.IsFloating( "find" ) && tabs.Items.OfType<TabItem>().Select( tab => tab.Tag as string ).SequenceEqual( order ) && ReferenceEquals( find, studio.FindControl<TextBox>( "StudioFind" ) ) && editor.Text == draft && editor is { SelectionStart: 12, SelectionLength: 4 } );
            }
        } );
        // #646, #632 and #604: tool menu and palette dispatch only installed pane/action pairs.
        // A valid-looking prefix must never claim an absent tool or a misspelled action.
        Test( "Dock menu entries resolve the same exact commands as search in a reduced edition",
            () =>
        {
            var studio = OpenComposedStudio( services =>
                services.Remove( services.Single( item => item.ImplementationInstance is PanelDefinition { Id: "source" } ) ) );
            Check( !studio.HandlesCommand( "tool:show:source" ) );
            Check( !studio.HandlesCommand( "tool:show:unknown" ) );
            Check( !studio.HandlesCommand( "tool:unknown:find" ) );
            Check( !studio.HandlesCommand( "tool:show:find:other" ) );

            Execute( studio, "tool-docking" );
            var menu = studio.Commands[ "tool-docking" ].Append( studio.GlobalStatus )
                .Select( control => control.ContextMenu )
                .Single( candidate => candidate?.IsOpen == true )!;
            var items = menu.Items.OfType<MenuItem>().SelectMany( parent => parent.Items.OfType<MenuItem>() ).ToArray();
            var commands = items.Select( item => ( string ) item.Tag! ).ToHashSet( StringComparer.Ordinal );
            Check( commands.Count == items.Length && commands.All( studio.HandlesCommand ) );
            Check( commands.All( id => studio.SearchCommandsFor( id ).Any( match => match.Id == id ) ) );
            Check( !studio.SearchCommandsFor( "tool:show:source" ).Any( match => match.Id == "tool:show:source" ) );
            var move = items.Single( item => Equals( item.Tag, "tool:right:find" ) );
            move.RaiseEvent( new RoutedEventArgs( MenuItem.ClickEvent ) );
            Pump( studio.CommandTask );
            Check( studio.ToolDock!.RegionFor( "find" ) == DockRegion.Right );
            Check( studio.GlobalStatus.Text == UiText.Format( UiText.Panel, UiText.FindInEPUB, UiText.DockRight ) );
            menu.Close();
            studio.CloseTestSession();
        } );

        Test( "Canceled owner closing keeps floating tool redocking active and search exposes every pane action without pointer dragging",
            () =>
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
                Check( studio.SearchCommandsFor( action + " find" ).Any( match => match.Id == "tool:" + action + ":find" ) );
            }

            Execute( studio, "tool:float:find" );
            var window = studio.ToolDock!.FloatingWindow( "find" )!;
            studio.Close();
            Dispatcher.UIThread.RunJobs();
            Check( studio.IsVisible && window.IsVisible && buffer.Modified );
            window.Close();
            Dispatcher.UIThread.RunJobs();
            Check( !studio.ToolDock.IsFloating( "find" ) && !studio.ToolDock.IsHidden( "find" ) && buffer.Modified );
            Execute( studio, "tool:right:find" );
            Check( studio.ToolDock.RegionFor( "find" ) == DockRegion.Right );
            Execute( studio, "tool:hide:find" );
            Check( studio.ToolDock.IsHidden( "find" ) );
            Execute( studio, "tool:show:find" );
            Check( !studio.ToolDock.IsHidden( "find" ) );
        } );

        Test( "Docked hidden and floating Find keeps live draft search controls and result navigation connected",
            () =>
        {
            var ( studio, original, bytes ) = OpenNavigationBooks();
            Execute( studio, "current-html", "view-code" );
            var ( buffer, _ ) = ArrangeCodeDraft( studio, "book.xhtml", "<!-- unique-floating-needle -->" );
            var field = Find<TextBox>( studio, "StudioFind" );
            var results = Find<ListBox>( studio, "StudioFindResults" );
            Pump( studio.ChangeToolDockAsync( "left", "find" ) );
            RunFind( studio, "unique-floating-needle", 0 );
            Check( results.ItemCount == 1 && ReferenceEquals( field, studio.FindControl<TextBox>( "StudioFind" ) ) );
            Pump( studio.ChangeToolDockAsync( "float", "find" ) );
            field.Text = "judgement";
            Dispatcher.UIThread.RunJobs();
            Pump( studio.FindTask );
            Check( results.ItemCount > 0 && studio.ToolDock!.FloatingWindow( "find" )!.GetVisualDescendants().Contains( field ) );
            field.Text = "new-hidden-needle";
            Dispatcher.UIThread.RunJobs();
            Pump( studio.FindTask );
            Pump( studio.ChangeToolDockAsync( "hide", "find" ) );
            studio.Session.UpdateDraft( buffer, buffer.Draft + "<!-- new-hidden-needle -->" );
            Execute( studio, "focus-find" );
            Pump( studio.FindTask );
            Check( results.ItemCount == 1 && buffer.Modified && buffer.Draft.Contains( "unique-floating-needle" ) && Preserved( original, bytes ),
                $"Hidden Find result count {results.ItemCount}, {studio.State.ActiveSide}/{studio.State.ActivePath}, complete={studio.FindTask.IsCompleted}, status={Find<TextBlock>( studio, "StudioFindStatus" ).Text}" );
            studio.CloseTestSession();
        } );
        Test( "Visible floating Find refreshes after project replacement with identical paths and unchanged session version",
            () =>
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
            Check( list.ItemCount > 0 );
            var version = studio.Session.ChangeVersion;
            Pump( studio.LoadProjectLiveAsync( paths[ 1 ], confirmReplacement: true ) );
            Pump( studio.FindTask );
            Check( studio.Session.ChangeVersion == version && studio.ToolDock!.IsFloating( "find" ) && list.ItemCount == 0 );
        } );

        Test( "Floating validation remains connected to profile findings and command shortcuts across project writes",
            () =>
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
            Check( problems.ItemCount > 0 && ReferenceEquals( content, studio.ToolDock.ContentFor( "validation" ) ) );
            var path = Path.Combine( TempDirectory, "floating-shortcut-save.bookproof" );
            Pump( studio.SaveProjectToAsync( path ) );
            AppendToDraft( studio, "book.xhtml", "<!-- floating shortcut save -->" );
            var window = studio.ToolDock.FloatingWindow( "validation" )!;
            window.KeyPress( Key.S, CommandKey, PhysicalKey.S, "s" );
            window.KeyRelease( Key.S, CommandKey, PhysicalKey.S, "s" );
            Pump( studio.FloatingToolCommandTask );
            var reading = ReviewProject.LoadAsync( path );
            Pump( reading );
            Check( reading.GetAwaiter().GetResult().After!.GetDocumentSource( "book.xhtml" ).Contains( "floating shortcut save" ) && window is { IsVisible: true, IsEnabled: true } && ReferenceEquals( content, studio.ToolDock.ContentFor( "validation" ) ) );
        } );
        Test( "Floating tool file-write locks block layout mutations and redocking close until the snapshot finishes",
            () =>
        {
            var studio = OpenRevision( NavigationBook() );
            Pump( studio.ChangeToolDockAsync( "float", "find" ) );
            var window = studio.ToolDock!.FloatingWindow( "find" )!;
            var gate = new TaskCompletionSource( TaskCreationOptions.RunContinuationsAsynchronously );
            studio.Files.SaveProject = async ( project, path ) =>
                    {
                        await gate.Task;
                        await project.SaveAsync( path );
                    };
            var task = studio.SaveProjectToAsync( Path.Combine( TempDirectory, "floating-input-lock.bookproof" ) );
            Check( !window.IsEnabled );
            Pump( studio.ChangeToolDockAsync( "hide", "find" ) );
            window.Close();
            Check( window.IsVisible && studio.ToolDock.IsFloating( "find" ) );
            gate.SetResult();
            Pump( task );
            Check( window is { IsEnabled: true, IsVisible: true } && studio.ToolDock.IsFloating( "find" ) );
        } );

        Test( "Production tool docking moves real panes keeps content instances and supports hiding pinning and floating without changing drafts",
            () =>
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
            Check( studio.ToolDock!.RegionFor( "find" ) == DockRegion.Left && ReferenceEquals( find, studio.FindControl<TextBox>( "StudioFind" ) ) && find.IsFocused && ReferenceEquals( source, studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ] ) );
            Pump( studio.ChangeToolDockAsync( "right", "book" ) );
            Pump( studio.ChangeToolDockAsync( "pin", "book" ) );
            Check( studio.ToolDock.IsPinned( "book" ) && studio.State.InspectorPinned && ReferenceEquals( tree, studio.FindControl<TreeView>( "StudioBookTree" ) ) );
            Pump( studio.ChangeToolDockAsync( "float", "correction" ) );
            var floating = studio.ToolDock.FloatingWindow( "correction" )!;
            Check( floating.IsVisible && floating.Classes.Contains( "studio" ) && floating.GetVisualDescendants().Contains( correction ) );
            Pump( studio.ChangeToolDockAsync( "hide", "correction" ) );
            Check( studio.ToolDock.IsHidden( "correction" ) );
            Execute( studio, "focus-correction" );
            Check( !studio.ToolDock.IsHidden( "correction" ) && ReferenceEquals( correction, studio.FindControl<TextBox>( "StudioAfterChange" ) ) && studio.Session.Open( BookSide.Revision, "book.xhtml" ).Draft == draft && studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ].SelectionStart == 16 && studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ].SelectionLength == 4 );
        } );
        Test( "Production tool docking preserves default hierarchy and reveals hidden panes by their stable identities after region changes",
            () =>
        {
            var studio = OpenRevision( NavigationBook() );
            Check( studio.ToolDock is not null && studio.ToolDock.Count( DockRegion.Left ) == 2 && studio.ToolDock.RegionFor( "inspector" ) == DockRegion.Right );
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
                Check( dock.IsHidden( id ) );
                Pump( studio.ExecuteAsync( "focus-" + id ) );
                Check( !dock.IsHidden( id ) );
            }
            Pump( studio.ChangeToolDockAsync( "bottom", "inspector" ) );
            Execute( studio, "focus-inspector" );
            Check( ReferenceEquals( inspector, studio.FindControl<TabControl>( "StudioInspectorTabs" ) ) && dock.IsSelected( "inspector" ) );
        } );

        Test( "Document tab reordering retains source editor identity selection focus and all valid or invalid drafts",
            () =>
        {
            var studio = OpenStudio( "edit" );
            var book = NavigationBook();
            var bytes = Snapshot( book );
            Pump( studio.LoadBookAsync( BookSide.Revision, book ) );
            var originalTabs = studio.DocumentTabs.Items.OfType<TabItem>().ToArray();
            Execute( studio, "current-html", "view-code" );
            Check( studio.DocumentTabs.Items.OfType<TabItem>().SequenceEqual( originalTabs ) );
            var source = studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ];
            source.Text += "<!-- reorder draft -->";
            source.Select( 18, 4 );
            source.TextArea.Focus();
            var sibling = studio.Session.Open( BookSide.Revision, "second.xhtml" );
            studio.Session.UpdateDraft( sibling, "<invalid" );
            var draft = source.Text;
            var prompts = 0;
            studio.Answers.CloseDocument = _ =>
                    {
                        prompts ++;
                        return Task.FromResult( ConfirmationChoice.Cancel );
                    };
            Pump( studio.MoveDocumentTabAsync( new( BookSide.Revision, "book.xhtml" ), 1 ) );
            Check( studio.DocumentTabs.Items.OfType<TabItem>().SequenceEqual( originalTabs.Reverse() ) );
            Check( studio.State.OpenDocuments[ BookSide.Revision ].SequenceEqual( new[] { "second.xhtml", "book.xhtml" } ) && ReferenceEquals( source, studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ] ) && source is { SelectionStart: 18, SelectionLength: 4, IsKeyboardFocusWithin: true } && source.Text == draft && sibling.Draft == "<invalid" && prompts == 0 );
            studio.KeyPress( Key.PageUp, CommandKey | RawInputModifiers.Shift, PhysicalKey.PageUp, null );
            studio.KeyRelease( Key.PageUp, CommandKey | RawInputModifiers.Shift, PhysicalKey.PageUp, null );
            Pump( studio.DocumentTabActionTask );
            Check( studio.State.OpenDocuments[ BookSide.Revision ].SequenceEqual( new[] { "book.xhtml", "second.xhtml" } ) && ReferenceEquals( source, studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ] ) && Preserved( book, bytes ) );
            var tab = studio.DocumentTabs.Items.OfType<TabItem>().First();
            tab.ContextMenu!.Items.OfType<MenuItem>().Single( item => item.Header as string == "Move tab right" ).RaiseEvent( new RoutedEventArgs( MenuItem.ClickEvent ) );
            Pump( studio.DocumentTabActionTask );
            Check( studio.State.OpenDocuments[ BookSide.Revision ][ 1 ] == "book.xhtml" && source.Text == draft && sibling.Draft == "<invalid" );
        } );
        Test( "Document tab title dragging changes order without changing the active document or applying content",
            () =>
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
            Pump( studio.DocumentTabActionTask );
            Check( studio.State.OpenDocuments[ BookSide.Revision ].SequenceEqual( new[] { "second.xhtml", "book.xhtml" } ) && studio.State.ActivePath == "book.xhtml" && ReferenceEquals( editor, studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ] ) && !studio.Session.HasDrafts );
        } );
        // Introduced by ce1b8628 "Reorder source tabs by drag keyboard and context commands" (no issue cited):
        // reopening a tab restores its cached selection and keeps unrelated drafts, and reordered tab groups persist
        // independently. Issue #501 (TD-54): the view state read before the tab closed was never checked, so it is no
        // longer read. Issue #503 (TD-56): the project round trip calls the shared ReopenProject, so renaming the temp
        // folder member to TempDirectory leaves no copied block.
        Test( "Document tab opening restores cached selection keeps unrelated drafts and persists independent reordered groups",
            () =>
        {
            var studio = OpenBooks( NavigationBook(), NavigationBook() );
            Execute( studio, "current-html", "view-code" );
            var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
            studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ].Select( 12, 5 );
            Pump( studio.CloseDocumentTabAsync( new( BookSide.Revision, "book.xhtml" ) ) );
            var sibling = studio.Session.Open( BookSide.Revision, "second.xhtml" );
            studio.Session.UpdateDraft( sibling, "<invalid" );
            var prompts = 0;
            studio.Answers.CloseDocument = _ =>
                    {
                        prompts ++;
                        return Task.FromResult( ConfirmationChoice.Cancel );
                    };
            Pump( studio.OpenDocumentTabAsync( new( BookSide.Revision, "book.xhtml" ) ) );
            Check( prompts == 0 && studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ].SelectionStart == 12 && studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ].SelectionLength == 5 && sibling.Draft == "<invalid" && !buffer.Modified );
            sibling.Discard();
            Pump( studio.ReorderDocumentTabAsync( new( BookSide.Revision, "book.xhtml" ), 0 ) );
            Pump( studio.ReorderDocumentTabAsync( new( BookSide.Original, "second.xhtml" ), 0 ) );
            var revision = studio.State.OpenDocuments[ BookSide.Revision ].ToArray();
            var original = studio.State.OpenDocuments[ BookSide.Original ].ToArray();
            ReopenProject( studio, "reordered-tabs.bookproof" );
            Check( studio.State.OpenDocuments[ BookSide.Revision ].SequenceEqual( revision ) && studio.State.OpenDocuments[ BookSide.Original ].SequenceEqual( original ) );
        } );

        // Introduced by ceed3ee5 "Add safe document tab closing and retained empty workspaces" (no issue cited): close
        // controls keep the full source identity and close inactive clean tabs without changing the active draft.
        // Issue #501 (TD-54): the arranged Code editor is not read, so it is a discard.
        Test( "Document close controls retain full source identity and close inactive clean tabs without changing the active draft",
            () =>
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
            Check( close.IsVisible && ControlAutomationPeer.CreatePeerForElement( close ).GetName().Contains( "Revision document second.xhtml" ) );
            close.RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
            Pump( studio.DocumentTabActionTask );
            Check( prompts == 0 && studio.State.ActivePath == "book.xhtml" && buffer.Modified && buffer.Draft == draft && studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ].SelectionStart == 12 && studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ].SelectionLength == 4 && !studio.State.OpenDocuments[ BookSide.Revision ].Contains( "second.xhtml" ) && Preserved( original, bytes ) );
            studio.CloseTestSession();
        } );
        Test( "Document close cancel discard save and failed save preserve unrelated drafts and never remove EPUB resources",
            () =>
        {
            var studio = OpenStudio( "edit" );
            var book = NavigationBook();
            Pump( studio.LoadBookAsync( BookSide.Revision, book ) );
            Execute( studio, "current-html", "view-code" );
            var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
            var baseline = buffer.Draft;
            studio.Session.UpdateDraft( buffer, baseline + "<!-- close choices -->" );
            var sibling = studio.Session.Open( BookSide.Revision, "second.xhtml" );
            studio.Session.UpdateDraft( sibling, "<invalid" );
            var draft = buffer.Draft;
            studio.Answers.CloseDocument = _ => Task.FromResult( ConfirmationChoice.Cancel );
            Pump( studio.CloseDocumentTabAsync( new( BookSide.Revision, "book.xhtml" ) ) );
            Check( buffer.Draft == draft && studio.State.OpenDocuments[ BookSide.Revision ].Contains( "book.xhtml" ) && sibling.Draft == "<invalid" );
            var saved = Path.Combine( TempDirectory, "tab-close-save.bookproof" );
            sibling.Discard();
            Pump( studio.SaveProjectToAsync( saved ) );
            studio.Session.UpdateDraft( buffer, buffer.Draft + "<!-- save failure stays open -->" );
            studio.Session.UpdateDraft( sibling, "<invalid" );
            CloseRevisionTabAnswering( studio, "book.xhtml", ConfirmationChoice.Save );
            Check( buffer.Modified && studio.State.OpenDocuments[ BookSide.Revision ].Contains( "book.xhtml" ) && sibling.Draft == "<invalid" );
            CloseRevisionTabAnswering( studio, "book.xhtml", ConfirmationChoice.Discard );
            Check( !buffer.Modified && sibling is { Modified: true, Draft: "<invalid" } && book.Resources.ContainsKey( "book.xhtml" ) && !studio.State.OpenDocuments[ BookSide.Revision ].Contains( "book.xhtml" ) );
            sibling.Discard();
            studio.ActivateBookSource( BookSide.Revision, "book.xhtml" );
            Pump( studio.RefreshLiveAsync() );
            Execute( studio, "view-code" );
            studio.Session.UpdateDraft( buffer, buffer.Draft + "<!-- saved before closing -->" );
            studio.Answers.CloseDocument = _ => Task.FromResult( ConfirmationChoice.Save );
            Pump( studio.CloseDocumentTabAsync( new( BookSide.Revision, "book.xhtml" ) ) );
            Check( !studio.Session.HasDrafts && !studio.State.OpenDocuments[ BookSide.Revision ].Contains( "book.xhtml" ) && studio.Session.Project.After!.GetDocumentSource( "book.xhtml" ).Contains( "saved before closing" ) );
            var reading = ReviewProject.LoadAsync( saved );
            Pump( reading );
            Check( reading.GetAwaiter().GetResult().After!.GetDocumentSource( "book.xhtml" ).Contains( "saved before closing" ) );
            studio.CloseTestSession();
        } );
        Test( "Document close rejects a changed prompt context and supports keyboard closing the last tab without reopening it",
            () =>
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
            Check( buffer.Modified && buffer.Draft.Contains( "changed while prompting" ) && studio.State.OpenDocuments[ BookSide.Revision ].Contains( "book.xhtml" ) && studio.GlobalStatus.Text!.Contains( "changed" ) );
            buffer.Discard();
            Pump( studio.CloseDocumentTabAsync( new( BookSide.Revision, "second.xhtml" ) ) );
            var editor = studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ];
            editor.TextArea.Focus();
            studio.KeyPress( Key.W, CommandKey, PhysicalKey.W, "w" );
            studio.KeyRelease( Key.W, CommandKey, PhysicalKey.W, "w" );
            Pump( studio.DocumentTabActionTask );
            Check( studio.DocumentTabs.Items.Count == 0 && studio.State.ActivePath is null && studio.State.OpenDocuments[ BookSide.Revision ].Count == 0 && studio.Session.Project.After!.Resources.ContainsKey( "book.xhtml" ) && studio.EditorHost.GetVisualDescendants().OfType<TextBlock>().Any( text => text.Text!.Contains( "No document open" ) ) );
            var path = Path.Combine( TempDirectory, "closed-document-view.bookproof" );
            Pump( studio.SaveProjectToAsync( path ) );
            Pump( studio.LoadProjectLiveAsync( path ) );
            Check( studio.DocumentTabs.Items.Count == 0 && studio.State.ActivePath is null );
            studio.ActivateBookSource( BookSide.Revision, "book.xhtml" );
            Pump( studio.RefreshLiveAsync() );
            Check( studio.DocumentTabs.Items.Count == 1 && studio.State.OpenDocuments[ BookSide.Revision ].SequenceEqual( new[] { "book.xhtml" } ) );
        } );
    }
}
