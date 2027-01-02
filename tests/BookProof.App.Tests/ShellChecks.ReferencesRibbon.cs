using System.Globalization;
using Avalonia.Automation;
using Avalonia.Controls.Primitives;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.Ribbon;
using Vipl.BookProof.Ribbon.Rendering;

namespace Vipl.BookProof.App.Tests;

public sealed partial class ShellChecks
{
    [ Trait( "Category", "WindowsAcceptance" ) ]
    [ AvaloniaFact( DisplayName = "The header picker distinguishes the active workspace from its layout, offers every preset and replaces the View workspace group" ) ]
    public void HeaderLayoutPicker()
    {
        var studio = OpenBooks( NavigationBook(), NavigationBook() );
        ResizeStudio( studio, 1440 );
        var picker = studio.GetVisualDescendants().OfType<Button>().Single( button => button.Classes.Contains( "studio-layout-picker" ) );

        Execute( studio, "layout-edit" );
        Assert.Equal( UiText.WorkspaceEditTitle, Shown() );
        Assert.Equal( ControlsText.Format( ControlsText.TwoPartDetail, RibbonText.Workspaces, Shown() ), AutomationProperties.GetName( picker ) );
        var panel = ( Flyout ) picker.Flyout!;
        // #709. The compact header must expose the active layout and open the same gallery from the keyboard.
        var help = Assert.IsType<string>( ToolTip.GetTip( picker ) );
        Assert.Equal( help, AutomationProperties.GetHelpText( picker ) );
        Assert.Contains( ShortcutConvention.Current.Describe( Key.W, ShortcutKeys.Alt ), help, StringComparison.Ordinal );
        SendKey( picker, Key.W, KeyModifiers.Alt | KeyModifiers.Shift );
        Assert.False( panel.IsOpen );
        SendKey( picker, Key.W, KeyModifiers.Alt );
        Dispatcher.UIThread.RunJobs();
        Assert.True( panel.IsOpen );
        // #675, #709. Repeating Alt+W must leave the open gallery and its controls intact.
        var gallery = panel.Content;
        SendKey( picker, Key.W, KeyModifiers.Alt );
        Dispatcher.UIThread.RunJobs();
        Assert.True( panel.IsOpen );
        Assert.Same( gallery, panel.Content );
        // #726. Each task explains its purpose before a layout is requested. A preset must not silently switch Edit to Compare.
        var tasks = Assert.IsType<Control>( gallery, exactMatch: false ).GetLogicalDescendants().OfType<Button>().ToArray();
        Assert.DoesNotContain( tasks, row => row.Tag is string id && id.StartsWith( "layout-", StringComparison.Ordinal ) );
        foreach ( var kind in Enum.GetValues<WorkspaceKind>() )
        {
            var task = Assert.Single( tasks, row => row.Name == "StudioWorkspace" + kind );
            Assert.False( string.IsNullOrWhiteSpace( AutomationProperties.GetHelpText( task ) ) );
            Assert.Equal( kind == WorkspaceKind.Edit, task.Classes.Contains( "selected" ) );
        }
        SaveCapture( studio, "win19-726-workspace-picker.png" );
        ShowPickerLayouts( ( Control ) panel.Content! );
        var rows = ( ( Control ) panel.Content! ).GetLogicalDescendants().OfType<Button>().Where( row => row.Tag is string ).ToArray();
        Assert.False( Assert.Single( rows, row => Equals( row.Tag, "layout-compare" ) ).IsEnabled );
        Assert.True( Assert.Single( rows, row => Equals( row.Tag, "layout-reading" ) ).IsEnabled );
        var offered = rows.Select( row => ( string ) row.Tag! ).ToArray();
        // The layouts and their actions come from #354 and #357, the actions of a workspace of one's own from #431 and #432. #412 adds Manage workspaces.
        string[] presets =
        [
            "layout-edit", "layout-reading", "layout-source", "layout-proofreading", "layout-compare", "layout-pdf", "layout-validation",
            "layout-save-as", "layout-manage", "layout-reset", "workspace-customize", "workspace-manage", "workspace-import", "workspace-export", "maximize-editor"
        ];
        Assert.True( presets.SequenceEqual( offered ), "The picker panel does not list the layouts and their actions in the designed order: " + string.Join( ", ", offered ) );
        Assert.True( rows.Where( row => row.Classes.Contains( "selected" ) ).Select( row => row.Tag ).SequenceEqual( [ "layout-edit" ] ), "The picker panel does not mark exactly the current layout" );
        Assert.True( rows.Take( 7 ).All( row => row.GetLogicalDescendants().OfType<Border>().Any( part => part.Classes.Contains( "studio-layout-schematic" ) ) ), "A layout row has no schematic" );
        var back = ( ( Control ) panel.Content! ).GetLogicalDescendants().OfType<Button>().Single( button => button.Name == "StudioShowWorkspaces" );
        SaveCapture( studio, "win19-726-layout-picker.png" );
        back.RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
        Dispatcher.UIThread.RunJobs();
        Assert.Contains( ( ( Control ) panel.Content! ).GetLogicalDescendants().OfType<Button>(), button => button.Name == "StudioWorkspaceEdit" );
        panel.Hide();
        // #709. Home and command search open the same gallery as the header.
        Execute( studio, "workspace-choose" );
        Assert.True( panel.IsOpen && panel.Target == picker, "The Workspaces command did not open the gallery at the header" );
        panel.Hide();

        Execute( studio, "layout-compare" );
        CheckPicker( UiText.WorkspaceCompareTitle, RibbonText.RibbonFullComparison );
        Execute( studio, "layout-edit" );
        CheckPicker( UiText.WorkspaceEditTitle, RibbonText.RibbonEditing );

        // #709. A Reading arrangement inside Edit must not masquerade as the Reading workspace.
        Execute( studio, "workspace-choose" );
        ShowPickerLayouts( ( Control ) panel.Content! );
        var reading = ( ( Control ) panel.Content! ).GetLogicalDescendants().OfType<Button>().Single( row => Equals( row.Tag, "layout-reading" ) );
        reading.RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
        Pump( studio.WhenIdleAsync() );
        Assert.False( panel.IsOpen );
        Assert.Equal( WorkspaceKind.Edit, studio.State.ActiveWorkspace );
        CheckPicker( StudioWorkspaces.Title( studio.State.ActiveWorkspace ), ReadingText.RibbonReading );
        Assert.Equal( EditingArrangement.Reading, studio.State.EditingArrangement );
        SaveCapture( studio, "win19-726-reading-layout-in-edit.png" );
        ReopenProject( studio, "layout-name.bookproof" );
        CheckPicker( StudioWorkspaces.Title( studio.State.ActiveWorkspace ), ReadingText.RibbonReading );
        Assert.Equal( EditingArrangement.Reading, studio.State.EditingArrangement );
        Execute( studio, "layout-edit" );
        CheckPicker( UiText.WorkspaceEditTitle, RibbonText.RibbonEditing );
        Assert.Equal( EditingArrangement.Editing, studio.State.EditingArrangement );

        var view = ( RibbonStrip ) SelectRibbonPage( studio, StudioRibbonTab.View ).Content!;
        Assert.True( view.Children.OfType<RibbonGroup>().All( group => AutomationProperties.GetName( group ) != ShellText.Workspace ), "View still duplicates the workspace layouts" );

        ResizeStudio( studio, 800 );
        Assert.True( picker.IsEffectivelyVisible && !picker.GetVisualDescendants().OfType<TextBlock>().Single().IsVisible, "A narrow header does not reduce the picker to its icon" );
        studio.CloseTestSession();
        return;

        void CheckPicker( string workspace, string layout )
        {
            Assert.Equal( workspace, Shown() );
            Assert.Contains( layout, Assert.IsType<string>( ToolTip.GetTip( picker ) ), StringComparison.Ordinal );
        }

        string Shown() => picker.GetVisualDescendants().OfType<TextBlock>().Single().Text!;
    }

    [ AvaloniaFact( DisplayName = "The Compare tab exists only in the comparison workspace and Start comparison opens it without changing the books" ) ]
    public void ContextualCompareTab()
    {
        var ( studio, booksPreserved ) = OpenTwoNavigationBooks();
        var compare = studio.Ribbon.Items.OfType<TabItem>().Single( tab => Equals( tab.Tag, StudioRibbonTab.Compare ) );

        Execute( studio, "mode-edit" );
        Assert.True( !compare.IsVisible && studio.State.RibbonTab != StudioRibbonTab.Compare, "Compare stays in the header of the editing workspace" );
        var view = ( RibbonStrip ) SelectRibbonPage( studio, StudioRibbonTab.View ).Content!;
        Assert.True( studio.Commands[ "mode-compare" ].Any( control => control.GetVisualAncestors().Contains( view ) ), "View has no Start comparison command" );

        Execute( studio, "mode-compare" );
        Assert.True( compare.IsVisible && studio.State is { Mode: WorkMode.Compare, RibbonTab: StudioRibbonTab.Compare }, "Start comparison did not open the Compare tab" );
        SelectRibbonPage( studio, StudioRibbonTab.Home );
        Assert.True( compare.IsVisible, "Compare left the header when another tab was selected" );

        Execute( studio, "mode-edit" );
        Assert.False( compare.IsVisible, "Compare stays after the explicit return to the editor" );
        Assert.True( booksPreserved(), "Switching workspaces changed a book" );
    }

    [ Trait( "Category", "WindowsAcceptance" ) ]
    [ AvaloniaFact( DisplayName = "Start comparison asks for the missing original, keeps the editing workspace and its draft on cancel and compares once a source is chosen" ) ]
    public void StartComparisonChoosesOriginal()
    {
        var ( studio, code, _, start ) = OpenHelloInCode();
        code.Document.Insert( start, "x" );
        Dispatcher.UIThread.RunJobs();
        var draft = studio.Session.Open( BookSide.Revision, "book.xhtml" ).Draft;
        var revision = Snapshot( studio.Session.Project.After! );
        var compare = studio.Ribbon.Items.OfType<TabItem>().Single( tab => Equals( tab.Tag, StudioRibbonTab.Compare ) );
        var asked = new List<string>();

        studio.Files.Pick = Cancel;
        Execute( studio, "mode-compare" );
        Assert.True( asked.SequenceEqual( [ ShellText.OpenOriginalBook ] ), "Start comparison did not ask for the original: " + string.Join( ", ", asked ) );
        Assert.True( studio.State.Mode == WorkMode.Edit && !compare.IsVisible && studio.GlobalStatus.Text == UiText.ComparisonNeedsAnOriginal, "A cancelled choice left the editing workspace: " + studio.GlobalStatus.Text );
        Assert.True( studio.Session.Open( BookSide.Revision, "book.xhtml" ).Draft == draft && Preserved( studio.Session.Project.After!, revision ), "Cancelling the source choice touched the draft or the book" );

        var original = Path.Combine( RepositoryRoot, "samples/original.html" );
        studio.Files.Pick = ( _, _ ) => Task.FromResult<string?>( original );
        // #743. The chosen file is still only a preview. No original is linked until the user accepts it.
        var ( preview, opening ) = OpenViewDialog<DialogView>( studio, "mode-compare" );
        Assert.Equal( ControlsText.Preview, preview.Title );
        Assert.Null( studio.Session.Project.Before );
        SaveCapture( preview, "win19-743-original-preview.png" );
        InvokeTextDialogButton( preview, ShellText.OpenOriginalBook, opening );
        Pump( studio.RefreshLiveAsync() );
        Assert.True( studio.Session.Project.Before is not null && studio.State.Mode == WorkMode.Compare && compare.IsVisible, "Choosing the original did not start the comparison: " + studio.GlobalStatus.Text );
        Assert.True( studio.Session.Open( BookSide.Revision, "book.xhtml" ).Draft == draft, "Starting the comparison lost the draft" );

        // With both sources present the command no longer asks.
        asked.Clear();
        studio.Files.Pick = Cancel;
        Execute( studio, "mode-edit", "mode-compare" );
        Assert.True( asked.Count == 0 && studio.State.Mode == WorkMode.Compare, "A complete project was asked for a source again" );
        studio.CloseTestSession();
        return;

        // Every choice is recorded and cancelled until a file is scripted.
        Task<string?> Cancel( string title, string[] patterns )
        {
            asked.Add( title );
            return Task.FromResult<string?>( null );
        }
    }

    [ AvaloniaFact( DisplayName = "Each textual pane switches Code, Split and Design from its own header without changing the other pane or its draft" ) ]
    public void PaneEditorModes()
    {
        var ( studio, booksPreserved ) = OpenTwoNavigationBooks();
        Execute( studio, "two-way" );

        var revisionBefore = Shown( BookSide.Revision );
        Choose( BookSide.Original, EditorView.Code );
        Assert.True( Shown( BookSide.Original ) == EditorView.Code, "The Original pane did not switch to Code: " + Shown( BookSide.Original ) );
        Assert.True( Shown( BookSide.Revision ) == revisionBefore, "Switching the Original pane changed the Revision pane" );
        Assert.True( studio.State.ActiveSide == BookSide.Original, "The pane whose mode was chosen did not become active" );

        Choose( BookSide.Revision, EditorView.Split );
        Assert.True( Shown( BookSide.Revision ) == EditorView.Split && Shown( BookSide.Original ) == EditorView.Code, "The panes do not keep independent modes" );
        Assert.True( Enum.GetValues<EditorView>().All( view => AutomationProperties.GetName( Mode( BookSide.Revision, view ) ) is { Length: > 0 } ), "A pane mode has no accessible name" );
        // #731. Wide editing panes show localized labels alongside the accessible mode choices.
        Execute( studio, "mode-edit" );
        ResizeStudio( studio, 1600 );
        Settle( studio );
        Assert.Equal( ControlsText.Text, Caption( EditorView.Design ) );
        Assert.Equal( DocumentSurfacesText.Split, Caption( EditorView.Split ) );
        Assert.Equal( DocumentSurfacesText.Code, Caption( EditorView.Code ) );
        Choose( BookSide.Revision, EditorView.Code );
        Assert.True( Shown( BookSide.Revision ) == EditorView.Code && studio.State.Editor == EditorView.Code, "The editing pane did not switch from its own header" );
        Choose( BookSide.Revision, EditorView.Design );
        Assert.True( Shown( BookSide.Revision ) == EditorView.Design && Enum.GetValues<EditorView>().Count( view => Mode( BookSide.Revision, view ).IsChecked == true ) == 1,
            "The editing pane shows more than one mode as chosen" );
        Assert.True( booksPreserved(), "Switching a pane mode changed a book" );
        studio.CloseTestSession();
        return;

        ToggleButton Mode( BookSide side, EditorView view ) => studio.GetVisualDescendants()
            .OfType<ToggleButton>()
            .Single( button => button.Name == $"Studio{side}Mode{view}" );

        EditorView Shown( BookSide side ) => Enum.GetValues<EditorView>().Single( view => Mode( side, view ).IsChecked == true );

        string? Caption( EditorView view ) => Mode( BookSide.Revision, view ).GetVisualDescendants().OfType<TextBlock>().Single( label => label.IsVisible ).Text;

        void Choose( BookSide side, EditorView view )
        {
            Mode( side, view ).RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
            PumpCommand( studio );
            Settle( studio );
        }
    }

    // #647, #646 and #354: status buttons use the same router as the View ribbon.
    // One click must not run a synchronous toggle twice, or offer an absent panel.
    [ AvaloniaFact( DisplayName = "A status click toggles the installed Issues panel exactly once" ) ]
    public void StatusIssueToggle()
    {
        var studio = OpenRevision( NavigationBook() );
        var button = Find<Button>( studio, "StudioStatusIssues" );
        var dock = studio.ToolDock!;
        Assert.True( dock.IsHidden( "issues" ) );
        button.RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
        PumpCommand( studio );
        Settle( studio );
        Assert.True( dock.IsSelected( "issues" ) && !dock.IsHidden( "issues" ) );
        button.RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
        PumpCommand( studio );
        Settle( studio );
        Assert.True( dock.IsHidden( "issues" ) );
    }

    // #647 and #412: an edition may omit the language field. An extra comparison-only field
    // precedes the built-in progress and disappears with its divider on returning to Edit.
    [ AvaloniaFact( DisplayName = "Registered status fields follow the current workspace and hide their own divider" ) ]
    public void StatusProviderChecks()
    {
        const string id = "ComparisonContext";
        var studio = OpenComposedStudio( services =>
        {
            services.Remove( services.Single( entry => entry.ImplementationInstance is StatusContribution { Id: "StudioStatusLanguage" } ) );
            services.AddSingleton( new StatusContribution( id, StatusPosition.BeforeMessage, 5, StudioClasses.Muted,
                context => context.Progress is null ? null : ShellText.Compare ) );
        } );
        Assert.True( studio.FindControl<TextBlock>( "StudioStatusLanguage" ) is null );
        var label = Find<TextBlock>( studio, id );
        var reviewed = Find<TextBlock>( studio, "StudioStatusReviewed" );
        var panel = ( Grid ) label.Parent!;
        var divider = panel.Children.OfType<Border>().Single( item => Grid.GetColumn( item ) == Grid.GetColumn( label ) + 1 );
        Assert.True( Grid.GetColumn( divider ) < Grid.GetColumn( reviewed ) );
        Assert.True( !label.IsVisible && !divider.IsVisible );
        Execute( studio, "two-way" );
        Assert.True( label.IsVisible && label.Text == ShellText.Compare );
        Assert.True( divider.IsVisible && reviewed.IsVisible );
        Execute( studio, "mode-edit" );
        Assert.True( !label.IsVisible && !divider.IsVisible && !reviewed.IsVisible );
    }

    // Since 03b27e89 (Refs #354, V8.2 status bar design): save state, drafts, issues and validation are separate segments,
    // save and drafts in the accent colour and issues in the warning colour, at the status text size. The colour and size
    // check guards the regression of 6455617e (TD-30, #529), where the drafts and issues labels lost their theme classes
    // and the approved baselines of build 817 caught it.
    [ AvaloniaFact( DisplayName = "The status bar shows save state, drafts, issues and validation as separate segments and steps the zoom" ) ]
    public void StatusSegments()
    {
        var ( studio, code, _, start ) = OpenHelloInCode();
        var save = Find<TextBlock>( studio, "StudioStatusSaveState" );
        var drafts = Find<Button>( studio, "StudioStatusDrafts" );
        var issues = Find<Button>( studio, "StudioStatusIssues" );

        Assert.True( save.Text == studio.SaveLabel.Text && Shown( drafts ) == UiText.Format( ShellText.StatusDraftCount, 0 ) && Shown( issues ) == UiText.Format( ShellText.StatusIssueCount, 0 ),
            "The segments do not start from the saved book: " + save.Text + ", " + Shown( drafts ) + ", " + Shown( issues ) );
        var accent = SolidColor( ( IBrush ) studio.FindResource( studio.ActualThemeVariant, "Studio.Accent" )! );
        Assert.True( SolidColor( Caption( drafts ).Foreground ) == accent && SolidColor( save.Foreground ) == accent
               && SolidColor( Caption( issues ).Foreground ) == SolidColor( ( IBrush ) studio.FindResource( studio.ActualThemeVariant, "Studio.Warning" )! )
               && Caption( drafts ).FontSize.Equals( save.FontSize ) && Caption( issues ).FontSize.Equals( save.FontSize ),
            "The drafts and issues segments lost the status colours or size of the design" );
        Control[] order = [ save, drafts, issues, Find<Button>( studio, "StudioValidationStatus" ) ];
        var positions = order.Select( segment => segment.TranslatePoint( default, studio )!.Value.X ).ToArray();
        Assert.True( positions.SequenceEqual( positions.Order() ) && positions.Distinct().Count() == order.Length, "The segments are not in the designed order" );

        code.Document.Insert( start, "x" );
        Dispatcher.UIThread.RunJobs();
        Pump( studio.RefreshLiveAsync() );
        Assert.True( Shown( drafts ) == UiText.Format( ShellText.StatusDraftCount, 1 ) && save.Text == studio.SaveLabel.Text, "A draft did not reach the status segments: " + Shown( drafts ) );

        // The editor header reads title, book file, resource and edit state from the left.
        var header = SourceHeader( studio, BookSide.Revision );
        Assert.True( header.GetVisualDescendants().OfType<TextBlock>().First().Text == DocumentSurfacesText.CurrentEpubTitle && Label( "Book" ) is { IsVisible: true } bookName && bookName.Text == studio.Session.Project.After!.Name
               && Label( "File" ).Text == "book.xhtml" && Label( "Role" ).FindAncestorOfType<Border>()!.Classes.Contains( "studio-source-badge" ),
            "The editor header does not identify the book, resource and state" );
        var paneCommands = header.GetVisualDescendants().OfType<Button>()
            .Where( button => button.Classes.Contains( "studio-pane-command" ) )
            .Select( AutomationProperties.GetName )
            .ToArray();
        Assert.True( paneCommands.SequenceEqual( [ RibbonText.RibbonStartComparison, DocumentSurfacesText.MaximizeEditor ] ), "The editing header lacks its comparison and maximize commands: " + string.Join( ", ", paneCommands ) );
        Assert.True( Left( "Book" ) < Left( "File" ) && Left( "File" ) < Left( "Role" ), "The header identity is out of order" );

        var zoom = Find<Slider>( studio, "StudioZoom" );
        var before = zoom.Value;
        var steps = studio.GetVisualDescendants().OfType<Button>().Where( button => button.Classes.Contains( "studio-status-zoom-step" ) ).ToArray();
        Assert.True( steps.Length == 2 && steps.Select( AutomationProperties.GetName ).SequenceEqual( [ ShellText.ZoomOut, ShellText.ZoomIn ] ), "The zoom slider lacks its two named step buttons" );
        steps[ 1 ].RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
        Dispatcher.UIThread.RunJobs();
        var enlarged = zoom.Value;
        Assert.True( enlarged > before, "Zoom in did not move the slider" );
        steps[ 0 ].RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
        Dispatcher.UIThread.RunJobs();
        Assert.True( zoom.Value < enlarged, "Zoom out did not move the slider back: " + zoom.Value + " after " + enlarged );
        studio.CloseTestSession();
        return;

        string Shown( Button segment ) => Caption( segment ).Text!;

        TextBlock Caption( Button segment ) => ( TextBlock ) segment.Content!;

        TextBlock Label( string name ) => header.GetVisualDescendants().OfType<TextBlock>().Single( label => label.Name == "StudioRevisionSource" + name );
        double Left( string name ) => Label( name ).TranslatePoint( default, studio )!.Value.X;
    }

    [ AvaloniaFact( DisplayName = "Side panels carry a header that names the selected panel and pins, configures and hides it" ) ]
    public void DockHeaders()
    {
        var ( studio, booksPreserved ) = OpenTwoNavigationBooks();
        var dock = studio.ToolDock!;

        Execute( studio, "focus-book" );
        Assert.True( Title( "Left" ) == ControlsText.Contents && Title( "Right" ) == UiText.Inspector, $"Headers name {Title( "Left" )} and {Title( "Right" )}" );
        Execute( studio, "focus-changes" );
        Assert.True( Title( "Left" ) == ControlsText.Changes, "The header did not follow the selected panel: " + Title( "Left" ) );

        var pin = ( ToggleButton ) Action( "Left", ShellText.PinPanel );
        Click( pin );
        Assert.True( dock.IsPinned( "changes" ) && pin.IsChecked == true && studio.State.NavigatorPinned, "Pin did not pin the selected panel" );
        Click( pin );
        Assert.True( !dock.IsPinned( "changes" ) && pin.IsChecked == false, "Pin did not release the selected panel" );

        Click( Action( "Left", ShellText.HidePanel ) );
        Assert.True( dock.IsHidden( "changes" ) && Title( "Left" ) == ControlsText.Contents, "Hide did not close only the selected panel" );
        Click( Action( "Right", ShellText.HidePanel ) );
        Dispatcher.UIThread.RunJobs();
        Assert.True( studio.State.InspectorHidden, "The Inspector header did not hide the Inspector" );
        // The status bar reports the review progress only while a comparison is open.
        var reviewed = Find<TextBlock>( studio, "StudioStatusReviewed" );
        Execute( studio, "two-way" );
        var total = Find<ListBox>( studio, "StudioChanges" ).ItemCount;
        Assert.True( reviewed.IsVisible && reviewed.Text == UiText.Format( ReviewText.StatusReviewedOfTotal, studio.Session.Project.Reviewed.Count, total ),
            $"Review progress: {reviewed.Text} for {total} changes" );
        Execute( studio, "mode-edit" );
        Assert.False( reviewed.IsVisible, "The editing workspace still shows review progress" );
        Assert.True( booksPreserved(), "Panel headers changed a book" );
        studio.CloseTestSession();
        return;

        Grid Header( string region ) => Find<Grid>( studio, $"Studio{region}DockHeader" );

        // #709, "unclipped localized labels": a narrow panel cuts a long name, which its tip states.
        string Title( string region )
        {
            var title = Header( region ).GetVisualDescendants().OfType<TextBlock>().First();
            Assert.Equal( title.Text, ToolTip.GetTip( title ) );
            return title.Text!;
        }

        Control Action( string region, string name ) => Header( region ).GetVisualDescendants().OfType<Control>().Single( action => AutomationProperties.GetName( action ) == name );

        void Click( Control action ) => action.RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
    }

    // #742. Choose each embedded example from the empty window without creating a fictitious recent path.
    [ Trait( "Category", "WindowsAcceptance" ) ]
    [ AvaloniaTheory( DisplayName = "Book menu filters and opens each sample without adding a file to history" ) ]
    [ InlineData( "revision.epub" ) ]
    [ InlineData( "original.html" ) ]
    [ InlineData( "source.pdf" ) ]
    public void OpensBundledSampleFromEmptySession( string name )
    {
        var studio = Track( new StudioWindow( ScriptedRuntime() ) );
        studio.Show();
        var history = studio.RecentFiles.Read();
        Execute( studio, "sample:missing.epub" );
        Assert.Null( studio.Session.Project.After );
        var recent = OpenBookMenu( studio ).Recent;
        Assert.Single( recent.Children.OfType<TextBox>() ).Text = name.ToUpperInvariant();
        Dispatcher.UIThread.RunJobs();
        var samples = Assert.Single( recent.Children.OfType<StackPanel>() );
        var sample = Assert.Single( samples.Children.OfType<Button>() );
        Assert.Equal( name, AutomationProperties.GetName( sample ) );
        sample.RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
        Pump( studio.WhenIdleAsync() );
        var project = studio.Session.Project;
        Assert.Equal( name, name switch
        {
            "revision.epub" => project.After?.Name,
            "original.html" => project.Before?.Name,
            _ => project.PdfName
        } );
        Assert.Equal( history, studio.RecentFiles.Read() );
        SaveCapture( studio, $"win19-742-opened-{Path.GetFileNameWithoutExtension( name )}.png" );
    }

    // #742. Exercise the actual menu events and reconstruct the shell from persisted preferences.
    [ Trait( "Category", "WindowsAcceptance" ) ]
    [ AvaloniaFact( DisplayName = "Pinned and reordered Book menu entries survive a fresh window" ) ]
    public void RestoresBookMenuOrder()
    {
        var studio = Start();
        var first = Path.Combine( TempDirectory, "first.epub" );
        var second = Path.Combine( TempDirectory, "second.epub" );
        studio.RecentFiles.Remember( RecentFileKind.Revision, first );
        studio.RecentFiles.Remember( RecentFileKind.Revision, second );
        var recent = OpenBookMenu( studio ).Recent;
        Choose( first, ShellText.Pin );
        Choose( second, ShellText.Pin );
        Choose( second, ShellText.MoveRecentDown );
        studio.Close();
        var reopened = Start();
        var restored = OpenBookMenu( reopened ).Recent;
        Assert.Equal( new[] { first, second }, restored.Children.OfType<Button>().Select( AutomationProperties.GetName ) );
        Assert.All( restored.Children.OfType<Button>(),
            row => Assert.Contains( row.ContextMenu!.Items.OfType<MenuItem>(), item => Equals( item.Header, ShellText.Unpin ) ) );
        SaveCapture( reopened, "win19-742-restored-pins.png" );
        return;

        StudioWindow Start()
        {
            var window = Track( new StudioWindow( ScriptedRuntime( configurationDirectory: TempDirectory ) ) );
            window.Show();
            return window;
        }

        void Choose( string path, string title )
        {
            var row = recent.Children.OfType<Button>().Single( button => AutomationProperties.GetName( button ) == path );
            var action = row.ContextMenu!.Items.OfType<MenuItem>().Single( item => Equals( item.Header, title ) );
            Assert.True( action.IsEnabled );
            action.RaiseEvent( new RoutedEventArgs( MenuItem.ClickEvent ) );
        }
    }

    private static ( Button Save, StackPanel Recent ) OpenBookMenu( StudioWindow studio )
    {
        Execute( studio, "application-menu" );
        Dispatcher.UIThread.RunJobs();
        var save = studio.Commands[ "save" ].OfType<Button>().Single( button => button.Classes.Contains( "studio-application-command" ) );
        return ( save, ( ( Grid ) save.Parent!.Parent! ).Children.OfType<StackPanel>().Single( column => column.Classes.Contains( "studio-application-recent" ) ) );
    }

    [ Trait( "Category", "WindowsAcceptance" ) ]
    [ AvaloniaFact( DisplayName = "The application menu groups its commands in captioned sections beside the recent projects and files" ) ]
    public void ApplicationMenuSections()
    {
        var studio = OpenNavigationRevision();
        var ( save, recent ) = OpenBookMenu( studio );
        var commands = ( StackPanel ) save.Parent!;
        var captions = commands.Children.OfType<TextBlock>().Select( caption => caption.Text ).ToArray();
        string[] sections = [ ShellText.Project, ShellText.MenuSaveAndExport, ShellText.MenuSources, ShellText.MenuApplication, ShellText.Workspace, ShellText.BookHelp ];
        Assert.True( captions.SequenceEqual( sections.Select( section => section.ToUpper( CultureInfo.CurrentUICulture ) ) ), "Menu sections: " + string.Join( ", ", captions ) );
        var offered = commands.Children.OfType<Button>().Select( row => ( string ) row.Tag! ).ToArray();
        string[] expected = [ "new-project", "open-project", "open-revision", "close-project", "save", "save-project-as", "save-project-copy", "export", "export-xhtml", "open-original", "open-pdf", "project-properties", "revert-project", "settings", "mode-compare", "command-search" ];
        Assert.True( expected.SequenceEqual( offered ), "Menu commands: " + string.Join( ", ", offered ) );
        Assert.True( commands.Children.OfType<Button>().All( row => row.GetVisualDescendants().OfType<TextBlock>().Any( label => !string.IsNullOrEmpty( label.Text ) ) ),
            "A menu row has no label" );
        Assert.True( save.GetVisualDescendants().OfType<TextBlock>().Count() == 2, "Save does not show its shortcut" );

        Assert.True( recent.Children.OfType<TextBlock>().Select( title => title.Text ).Intersect( [ ShellText.RecentProjects, ShellText.RecentFiles ] ).Count() == 2, "The recent column lacks its two lists" );
        Assert.True( recent.TranslatePoint( default, studio )!.Value.X > commands.TranslatePoint( default, studio )!.Value.X, "Recent items are not beside the commands" );
        SaveCapture( studio, "win19-742-book-menu.png" );

        // A long path is trimmed inside its row; the row still names the whole path.
        KeyStroke( TopLevel.GetTopLevel( save )!, Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null );
        var folder = Path.Combine( Path.GetTempPath(), string.Join( Path.DirectorySeparatorChar, Enumerable.Repeat( "a-rather-long-folder-name", 6 ) ) );
        var project = Path.Combine( folder, "A project with a remarkably long descriptive title for its editorial review round.bookproof" );
        var epub = Path.Combine( folder, "A revision file with an equally long and descriptive name for the same round.epub" );
        studio.RecentFiles.Remember( RecentFileKind.Project, project );
        studio.RecentFiles.Remember( RecentFileKind.Revision, epub );
        var trigger = Find<Button>( studio, "StudioApplicationMenu" );
        Assert.True( trigger.Focus() );
        Execute( studio, "application-menu" );
        Dispatcher.UIThread.RunJobs();
        studio.UpdateLayout();
        var rows = recent.Children.OfType<Button>().Where( row => row.Classes.Contains( "studio-application-recent-item" ) ).ToArray();
        Assert.True( rows.Select( AutomationProperties.GetName ).Intersect( [ Path.GetFullPath( project ), Path.GetFullPath( epub ) ] ).Count() == 2, "Recent rows do not name their whole paths" );
        Assert.True( rows.All( row => row.Bounds.Width <= recent.Bounds.Width + 1 && row.GetVisualDescendants().OfType<TextBlock>().All( label => label.Bounds.Right <= row.Bounds.Width + 1 ) ),
            "A long recent entry overflows its row" );

        // #742. Search the stored path, including the extension omitted from the primary label, without changing history.
        var search = Assert.Single( recent.Children.OfType<TextBox>() );
        search.Text = Path.GetFileName( epub ).ToUpperInvariant();
        Dispatcher.UIThread.RunJobs();
        var match = Assert.Single( recent.Children.OfType<Button>() );
        Assert.Equal( Path.GetFullPath( epub ), AutomationProperties.GetName( match ) );
        Assert.NotNull( match.ContextMenu );
        // #742 and #675. The newer EPUB belongs after the project when the search matches both sections.
        search.Text = folder;
        Dispatcher.UIThread.RunJobs();
        Assert.Equal( new[] { Path.GetFullPath( project ), Path.GetFullPath( epub ) }, recent.Children.OfType<Button>().Select( AutomationProperties.GetName ) );
        search.Text = "";
        Dispatcher.UIThread.RunJobs();
        Assert.Contains( recent.Children.OfType<Button>(), row => AutomationProperties.GetName( row ) == Path.GetFullPath( project ) );
        Assert.True( search.Focus() );
        KeyStroke( TopLevel.GetTopLevel( search )!, Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null );
        Dispatcher.UIThread.RunJobs();
        Assert.Same( trigger, studio.FocusManager.GetFocusedElement() );
    }

    [ AvaloniaFact( DisplayName = "View display options are check boxes that show and change the real document display state" ) ]
    public void ViewDisplayChecks()
    {
        var studio = OpenNavigationRevision();
        SelectRibbonPage( studio, StudioRibbonTab.View );
        string[] options = [ "toggle-page-markers", "show-blocks", "formatting-marks", "whitespace", "show-formatting", "show-ocr-diffs" ];
        Assert.True( options.All( id => Option( id ).GetVisualDescendants().OfType<Border>().Any( box => box.Classes.Contains( "studio-check-box" ) ) ), "A display option has no check box" );

        Assert.True( Option( "show-blocks" ).IsChecked == studio.State.ShowBlockBoundaries && Option( "toggle-page-markers" ).IsChecked == ( studio.State.PageBreaks != PageBreakDisplay.Hidden ),
            "The check boxes do not start from the document state" );
        var blocks = studio.State.ShowBlockBoundaries;
        Execute( studio, "show-blocks" );
        Assert.True( studio.State.ShowBlockBoundaries == !blocks && Option( "show-blocks" ).IsChecked == !blocks, "Block boundaries did not follow its command" );
        Execute( studio, "toggle-page-markers" );
        Assert.True( Option( "toggle-page-markers" ).IsChecked == ( studio.State.PageBreaks != PageBreakDisplay.Hidden ), "Page markers show a stale state" );

        Assert.True( Shown( UiText.ApplicationTheme ) == UiText.Caption( StudioAppearance.Current ), "The application theme choice does not show the theme in use: " + Shown( UiText.ApplicationTheme ) );
        // The theme gallery draws each theme as a small workspace and marks exactly the one in use; choosing another moves the mark.
        var themes = studio.Ribbon.GetVisualDescendants().OfType<Button>().Single( trigger => trigger.Classes.Contains( "studio-choice-trigger" ) && AutomationProperties.GetName( trigger ) == UiText.ApplicationTheme );
        var before = StudioAppearance.Current;
        Assert.True( Tiles().Length == StudioThemes.Choices.Length && Tiles().All( tile => tile.GetLogicalDescendants().OfType<Border>().Any( part => part.Classes.Contains( "studio-theme-miniature" ) ) ),
            "A theme has no miniature" );
        Assert.True( Marked().SequenceEqual( [ StudioThemes.Choices.Single( choice => choice.Preference == before ).Command ] ), "The gallery does not mark exactly the theme in use: " + string.Join( ",", Marked() ) );
        Execute( studio, "theme-graphite" );
        Assert.True( Marked().SequenceEqual( [ "theme-graphite" ] ) && Shown( UiText.ApplicationTheme ) == UiText.Caption( AppearancePreference.Graphite ), "Choosing a theme did not move the mark and the shown value" );
        // Issue #604 (commands no test named): the warm light theme is chosen and marked the same way.
        Execute( studio, "theme-warm-light" );
        Assert.True( Marked().SequenceEqual( [ "theme-warm-light" ] ) && Shown( UiText.ApplicationTheme ) == UiText.Caption( AppearancePreference.WarmLight ), "Warm light was not chosen and marked" );
        Execute( studio, StudioThemes.Choices.Single( choice => choice.Preference == before ).Command );

        var reading = Shown( DocumentSurfacesText.RibbonReadingStyle );
        Execute( studio, "reading-sepia" );
        Assert.True( Shown( DocumentSurfacesText.RibbonReadingStyle ) != reading && Shown( DocumentSurfacesText.RibbonReadingStyle ).Length > 0, "The reading style choice kept its previous value" );
        Execute( studio, "reading-book" );
        studio.CloseTestSession();
        return;

        ToggleButton Option( string id ) => CommandControls<ToggleButton>( studio, id, StudioRibbonTab.View ).Single( option => option.Classes.Contains( "studio-ribbon-check" ) );

        // The appearance choices read like drop-down lists: their label and the value in use.
        string Shown( string label ) => studio.Ribbon.GetVisualDescendants().OfType<Button>()
            .Single( trigger => trigger.Classes.Contains( "studio-choice-trigger" ) && AutomationProperties.GetName( trigger ) == label )
            .GetVisualDescendants().OfType<Border>().Single( value => value.Classes.Contains( "studio-choice-value" ) )
            .GetVisualDescendants().OfType<TextBlock>().Single().Text!;

        Button[] Tiles() => [ .. ( ( Control ) ( ( Flyout ) themes.Flyout! ).Content! ).GetLogicalDescendants().OfType<Button>().Where( tile => tile.Classes.Contains( "studio-theme-tile" ) ) ];

        string[] Marked()
        {
            ( ( Flyout ) themes.Flyout! ).ShowAt( themes );
            Dispatcher.UIThread.RunJobs();
            string[] marked = [ .. Tiles().Where( tile => tile.Classes.Contains( "selected" ) && tile.GetLogicalDescendants().OfType<Border>().Single( mark => mark.Classes.Contains( "studio-gallery-check" ) ).IsVisible ).Select( tile => ( string ) tile.Tag! ) ];
            ( ( Flyout ) themes.Flyout! ).Hide();
            return marked;
        }
    }

    [ AvaloniaFact( DisplayName = "Maximize editor hides every tool panel and the second use restores the exact previous layout without closing a tab" ) ]
    public void MaximizeEditorHidesEveryToolPanel()
    {
        var ( studio, booksPreserved ) = OpenTwoNavigationBooks();
        Execute( studio, "layout-edit" );
        var body = studio.Body;
        var before = Widths();
        var tabs = studio.State.OpenDocuments.ToDictionary( entry => entry.Key, entry => entry.Value.ToArray() );
        var layout = studio.State.ToolLayout;

        Execute( studio, "maximize-editor" );
        Assert.True( studio.EditorMaximized && Widths()[ 0 ] == 0 && Widths()[ 4 ] == 0, "Maximize left a side panel: " + string.Join( ",", Widths() ) );
        Assert.True( ReferenceEquals( studio.State.ToolLayout, layout ), "The maximized state replaced the saved tool layout" );

        Execute( studio, "maximize-editor" );
        Assert.True( !studio.EditorMaximized && Widths().SequenceEqual( before ), $"Restore gave {string.Join( ",", Widths() )} instead of {string.Join( ",", before )}" );
        Assert.True( studio.State.OpenDocuments.All( entry => entry.Value.SequenceEqual( tabs[ entry.Key ] ) ), "Maximize closed or reordered a document tab" );
        Assert.True( booksPreserved(), "Maximize changed a book" );
        studio.CloseTestSession();
        return;
        double[] Widths() => [ .. body.ColumnDefinitions.Select( column => column.Width.Value ) ];
    }

    // #381 and #684. Both directions must stop at the end of the note list and leave the active reference selected.
    [ AvaloniaFact( DisplayName = "Next and previous note move across the book's note references in reading order and report the ends" ) ]
    public void NextAndPreviousNoteMoveAcrossBookNoteReferences()
    {
        var book = Sample( "revision.epub" );
        const string notes = "<html xmlns='http://www.w3.org/1999/xhtml' xmlns:epub='http://www.idpf.org/2007/ops'><head><title>Notes</title></head><body>"
            + "<p id='first'>One<a id='r1' epub:type='noteref' href='#n1'>1</a> and two<a id='r2' epub:type='noteref' href='#n2'>2</a>.</p>"
            + "<aside id='n1' epub:type='footnote'><p>First note</p></aside><aside id='n2' epub:type='footnote'><p>Second note</p></aside></body></html>";
        Pump( book.ReplaceDocumentSourceAsync( "book.xhtml", notes ) );
        var studio = OpenRevision( book );
        var baseline = Snapshot( studio.Session.Project.After! );
        var code = PlaceCodeCaret( studio, BookSide.Revision, "book.xhtml", "One", 0 );

        Execute( studio, "next-note" );
        Assert.True( At() == "r1", "Next note did not reach the first reference: " + At() );
        Execute( studio, "next-note" );
        Assert.True( At() == "r2", "Next note did not reach the second reference: " + At() );
        Execute( studio, "next-note" );
        Assert.True( At() == "r2" && studio.GlobalStatus.Text == NavigationText.NoNextNote, "The end of the notes was not reported: " + studio.GlobalStatus.Text );
        Execute( studio, "previous-note" );
        Assert.True( At() == "r1", "Previous note did not return to the first reference: " + At() );
        Assert.True( Preserved( studio.Session.Project.After!, baseline ) && code.Text.Contains( "First note", StringComparison.Ordinal ), "Note navigation changed the book" );
        return;

        string? At() => studio.State.ViewFor( BookSide.Revision, "book.xhtml" ).Position?.ElementId;
    }

    // #573 and #647: after a wide layout hides More groups, Avalonia would measure that hidden button at zero.
    [ AvaloniaFact( DisplayName = "A ribbon reserves the same More groups space after widening and narrowing again" ) ]
    public void RibbonReservesSameMoreGroupsSpace()
    {
        var studio = OpenRevision( Sample( "revision.epub" ) );
        // The five groups of Format fit 360 DIP since #709. References has six.
        var strip = ( RibbonStrip ) SelectRibbonPage( studio, StudioRibbonTab.References ).Content!;
        var narrow = new Size( 360, double.PositiveInfinity );
        strip.Measure( narrow );
        var button = strip.OverflowButton;
        Assert.True( button is { IsVisible: true, DesiredSize.Width: > 0 } );
        var width = strip.DesiredSize.Width;
        var moved = strip.OverflowGroups.ToArray();
        Assert.True( moved.Length > 0 );
        strip.Measure( Size.Infinity );
        Assert.True( !button.IsVisible && strip.OverflowGroups.Count == 0 );
        strip.Measure( narrow );
        Assert.True( button.IsVisible && Math.Abs( strip.DesiredSize.Width - width ) < 1 && strip.OverflowGroups.SequenceEqual( moved ),
            "The second narrow layout forgot the width of More groups" );
    }

    // The complete caption check introduced in e52ca3fb still applies to #647's shared layout decisions.
    [ AvaloniaFact( DisplayName = "A collapsed ribbon group shows its whole caption" ) ]
    public void CollapsedRibbonGroupShowsWholeCaption()
    {
        var studio = OpenRevision( Sample( "revision.epub" ) );
        ResizeStudio( studio, 480 );
        var strip = ( RibbonStrip ) SelectRibbonPage( studio, StudioRibbonTab.Format ).Content!;
        var collapsed = strip.Children.OfType<RibbonGroup>().Where( group => group.Size == RibbonGroupSize.Collapsed ).ToArray();
        Assert.True( collapsed.Length > 0, "No Format group collapses at 480 DIP" );
        foreach ( var group in collapsed )
        {
            var caption = group.GetVisualDescendants().OfType<TextBlock>().Single();
            Assert.True( caption.Text == AutomationProperties.GetName( group ) && caption.TextTrimming == TextTrimming.None && caption.TextLayout.TextLines.All( line => !line.HasCollapsed ),
                "A collapsed group truncates its caption: " + caption.Text );

            // V18 (#709): the icon of the group, its caption and an arrow, whole and without a box, like the commands beside it.
            var trigger = ( Button ) group.Child!;
            var icons = trigger.GetVisualDescendants().OfType<Avalonia.Controls.Shapes.Path>().ToArray();
            Assert.True( icons.Length == 2 && icons[ 0 ].Data != icons[ 1 ].Data && icons[ 1 ].Data == StudioControls.IconGeometry( "chevron-down" ),
                $"{caption.Text} has no icon of its own" );
            var arrow = icons[ 1 ].FindAncestorOfType<Viewbox>()!;
            Assert.True( arrow.TranslatePoint( new( 0, arrow.Bounds.Height ), trigger )!.Value.Y <= trigger.Bounds.Height, $"The arrow of {caption.Text} does not fit its group" );
            Assert.True( SolidColor( trigger.Background ).A == 0 && SolidColor( trigger.BorderBrush ).A == 0, $"{caption.Text} has a box" );
        }
    }

    // Issue #354/#355 (References ribbon, commit 941f04da): the groups reordered for V18 (#709) and the tracked notice of each missing command. Issue #392
    // (citation style selector, then the same settings command in the inherited References ribbon) moved citation-style and then
    // Bibliography settings out of the gaps, so the References ribbon has no tracked notice left and Settings opens its own dialog.
    [ AvaloniaFact( DisplayName = "References groups notes, citations, bibliography, Zotero, navigation and captions and opens bibliography settings" ) ]
    public void ReferencesRibbon()
    {
        var studio = OpenRevision( Sample( "revision.epub" ) );
        studio.ActivateBookSource( BookSide.Revision, "book.xhtml" );
        Execute( studio, "view-design" );
        ResizeStudio( studio, 1440 );
        var initial = Snapshot( studio.Session.Project.After! );
        var version = studio.Session.ChangeVersion;

        var references = ( RibbonStrip ) SelectRibbonPage( studio, StudioRibbonTab.References ).Content!;
        string[] groups = [ NavigationText.RibbonNotes, RibbonText.RibbonCitations, RibbonText.RibbonBibliography, RibbonText.RibbonZotero, ReadingText.RibbonNavigation, RibbonText.RibbonCaptionsAndIndex ];
        Assert.True( references.Children.OfType<RibbonGroup>().Select( AutomationProperties.GetName ).SequenceEqual( groups ), "References groups differ from V18" );
        // #675, #687. Build 2456 hid every Zotero action behind a menu at the approved 1440 DIP width.
        var zotero = references.Children.OfType<RibbonGroup>().Single( group => AutomationProperties.GetName( group ) == RibbonText.RibbonZotero );
        Assert.True( zotero.Size != RibbonGroupSize.Collapsed, "The Zotero group collapsed at 1440 DIP" );

        // Existing note, navigation and index commands moved here with their identities; Insert keeps content, structure and links.
        string[] moved = [ "insert-footnote", "insert-endnote", "toc", "generate-toc", "insert-cross-reference", "insert-caption", "insert-index-entry" ];
        Assert.True( moved.All( id => studio.Commands[ id ].Any( control => control.GetVisualAncestors().Contains( references ) ) ), "A moved command is not placed on References" );
        var insert = ( RibbonStrip ) SelectRibbonPage( studio, StudioRibbonTab.Insert ).Content!;
        Assert.True( insert.Children.OfType<RibbonGroup>().Select( AutomationProperties.GetName ).SequenceEqual( [ EditWorkspaceText.Content, RibbonText.Structure, EditWorkspaceText.RibbonLinks ] ),
            "Insert groups differ from V8.2" );

        var ( settings, closing ) = OpenViewDialog<BibliographySettingsDialog>( studio, "bibliography-settings" );
        Assert.True( studio.Commands[ "bibliography-settings" ].Any( control => control.GetVisualAncestors().Contains( references ) ) && settings.Title == RibbonText.RibbonBibliographySettings,
            "Bibliography settings is not a References command with its own dialog" );
        InvokeTextDialogButton( settings, ControlsText.Cancel, closing );

        Assert.True( Preserved( studio.Session.Project.After!, initial ) && studio.Session.ChangeVersion == version, "A placeholder changed the book" );
    }
}
