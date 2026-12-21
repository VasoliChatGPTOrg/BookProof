using System.Globalization;
using Avalonia.Automation;
using Avalonia.Controls.Primitives;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.Ribbon;
using Vipl.BookProof.Ribbon.Rendering;

namespace Vipl.BookProof.App.Tests;

internal sealed partial class GuiSuite
{
    /// <summary>A 1440 DIP workspace with two navigation books and a check that neither book's bytes changed since.</summary>
    private ( StudioWindow Studio, Func<bool> BooksPreserved ) OpenTwoNavigationBooks() => OpenNavigationBooks( NavigationBook() );

    /// <summary>A 1440 DIP workspace with a navigation original and the given revision, and a check that neither book's bytes changed since.</summary>
    private ( StudioWindow Studio, Func<bool> BooksPreserved ) OpenNavigationBooks( Book revisionBook )
    {
        var studio = OpenBooks( NavigationBook(), revisionBook );
        ResizeStudio( studio, 1440 );
        var original = Snapshot( studio.Session.Project.Before! );
        var revision = Snapshot( studio.Session.Project.After! );
        return ( studio, () => Preserved( studio.Session.Project.Before!, original ) && Preserved( studio.Session.Project.After!, revision ) );
    }

    private void HeaderLayoutPicker() => Test( "The header layout picker names the active layout, offers every preset and replaces the View workspace group",
        () =>
    {
        var studio = OpenBooks( NavigationBook(), NavigationBook() );
        ResizeStudio( studio, 1440 );
        var picker = studio.GetVisualDescendants().OfType<Button>().Single( button => button.Classes.Contains( "studio-layout-picker" ) );

        Execute( studio, "layout-edit" );
        Check( Shown() == UiText.RibbonEditing && AutomationProperties.GetName( picker ) == UiText.RibbonLayoutPreset, "The picker does not name the editing layout: " + Shown() );
        var panel = ( Flyout ) picker.Flyout!;
        panel.ShowAt( picker );
        Dispatcher.UIThread.RunJobs();
        var rows = ( ( Control ) panel.Content! ).GetLogicalDescendants().OfType<Button>().Where( row => !row.Classes.Contains( "studio-workspace-choice" ) ).ToArray();
        var offered = rows.Select( row => ( string ) row.Tag! ).ToArray();
        string[] presets = [ "layout-edit", "layout-reading", "layout-source", "layout-proofreading", "layout-compare", "layout-pdf", "layout-validation", "layout-save-as", "layout-manage", "layout-reset", "workspace-customize", "workspace-import", "workspace-export", "maximize-editor" ];
        Check( presets.SequenceEqual( offered ), "The picker panel does not list the layouts and their actions in the designed order: " + string.Join( ", ", offered ) );
        Check( rows.Where( row => row.Classes.Contains( "selected" ) ).Select( row => row.Tag ).SequenceEqual( [ "layout-edit" ] ), "The picker panel does not mark exactly the current layout" );
        Check( rows.Take( 7 ).All( row => row.GetLogicalDescendants().OfType<Border>().Any( part => part.Classes.Contains( "studio-layout-schematic" ) ) ), "A layout row has no schematic" );
        panel.Hide();

        Execute( studio, "layout-compare" );
        Check( Shown() == UiText.RibbonFullComparison, "The picker kept the previous layout name: " + Shown() );
        Execute( studio, "layout-edit" );
        Check( Shown() == UiText.RibbonEditing );

        // The arrangement in use is the project's: a reopened project names it again.
        Execute( studio, "layout-reading" );
        Check( Shown() == ReadingText.RibbonReading && studio.State.EditingArrangement == EditingArrangement.Reading, "The picker does not name the reading arrangement: " + Shown() );
        ReopenProject( studio, "layout-name.bookproof" );
        Check( Shown() == ReadingText.RibbonReading && studio.State.EditingArrangement == EditingArrangement.Reading, "Reopening the project lost the arrangement in use: " + Shown() );
        Execute( studio, "layout-edit" );
        Check( Shown() == UiText.RibbonEditing && studio.State.EditingArrangement == EditingArrangement.Editing );

        var view = ( RibbonStrip ) SelectRibbonPage( studio, StudioRibbonTab.View ).Content!;
        Check( view.Children.OfType<RibbonGroup>().All( group => AutomationProperties.GetName( group ) != UiText.Workspace ), "View still duplicates the workspace layouts" );

        ResizeStudio( studio, 800 );
        Check( picker.IsEffectivelyVisible && !picker.GetVisualDescendants().OfType<TextBlock>().Single().IsVisible, "A narrow header does not reduce the picker to its icon" );
        studio.CloseTestSession();
        return;

        string Shown() => picker.GetVisualDescendants().OfType<TextBlock>().Single().Text!;
    } );

    private void ContextualCompareTab() => Test( "The Compare tab exists only in the comparison workspace and Start comparison opens it without changing the books",
        () =>
    {
        var ( studio, booksPreserved ) = OpenTwoNavigationBooks();
        var compare = studio.Ribbon.Items.OfType<TabItem>().Single( tab => Equals( tab.Tag, StudioRibbonTab.Compare ) );

        Execute( studio, "mode-edit" );
        Check( !compare.IsVisible && studio.State.RibbonTab != StudioRibbonTab.Compare, "Compare stays in the header of the editing workspace" );
        var view = ( RibbonStrip ) SelectRibbonPage( studio, StudioRibbonTab.View ).Content!;
        Check( studio.Commands[ "mode-compare" ].Any( control => control.GetVisualAncestors().Contains( view ) ), "View has no Start comparison command" );

        Execute( studio, "mode-compare" );
        Check( compare.IsVisible && studio.State is { Mode: WorkMode.Compare, RibbonTab: StudioRibbonTab.Compare }, "Start comparison did not open the Compare tab" );
        SelectRibbonPage( studio, StudioRibbonTab.Home );
        Check( compare.IsVisible, "Compare left the header when another tab was selected" );

        Execute( studio, "mode-edit" );
        Check( !compare.IsVisible, "Compare stays after the explicit return to the editor" );
        Check( booksPreserved(), "Switching workspaces changed a book" );
        studio.CloseTestSession();
    } );

    private void StartComparisonChoosesOriginal() => Test( "Start comparison asks for the missing original, keeps the editing workspace and its draft on cancel and compares once a source is chosen",
        () =>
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
        Check( asked.SequenceEqual( [ ShellText.OpenOriginalBook ] ), "Start comparison did not ask for the original: " + string.Join( ", ", asked ) );
        Check( studio.State.Mode == WorkMode.Edit && !compare.IsVisible && studio.GlobalStatus.Text == UiText.ComparisonNeedsAnOriginal, "A cancelled choice left the editing workspace: " + studio.GlobalStatus.Text );
        Check( studio.Session.Open( BookSide.Revision, "book.xhtml" ).Draft == draft && Preserved( studio.Session.Project.After!, revision ), "Cancelling the source choice touched the draft or the book" );

        var original = Path.Combine( _repositoryRoot, "samples/original.html" );
        studio.Files.Pick = ( _, _ ) => Task.FromResult<string?>( original );
        Execute( studio, "mode-compare" );
        Pump( studio.RefreshLiveAsync() );
        Check( studio.Session.Project.Before is not null && studio.State.Mode == WorkMode.Compare && compare.IsVisible, "Choosing the original did not start the comparison: " + studio.GlobalStatus.Text );
        Check( studio.Session.Open( BookSide.Revision, "book.xhtml" ).Draft == draft, "Starting the comparison lost the draft" );

        // With both sources present the command no longer asks.
        asked.Clear();
        studio.Files.Pick = Cancel;
        Execute( studio, "mode-edit", "mode-compare" );
        Check( asked.Count == 0 && studio.State.Mode == WorkMode.Compare, "A complete project was asked for a source again" );
        studio.CloseTestSession();
        return;

        // Every choice is recorded and cancelled until a file is scripted.
        Task<string?> Cancel( string title, string[] patterns )
        {
            asked.Add( title );
            return Task.FromResult<string?>( null );
        }
    } );

    private void PaneEditorModes() => Test( "Each textual pane switches Code, Split and Design from its own header without changing the other pane or its draft",
        () =>
    {
        var ( studio, booksPreserved ) = OpenTwoNavigationBooks();
        Execute( studio, "two-way" );

        var revisionBefore = Shown( BookSide.Revision );
        Choose( BookSide.Original, EditorView.Code );
        Check( Shown( BookSide.Original ) == EditorView.Code, "The Original pane did not switch to Code: " + Shown( BookSide.Original ) );
        Check( Shown( BookSide.Revision ) == revisionBefore, "Switching the Original pane changed the Revision pane" );
        Check( studio.State.ActiveSide == BookSide.Original, "The pane whose mode was chosen did not become active" );

        Choose( BookSide.Revision, EditorView.Split );
        Check( Shown( BookSide.Revision ) == EditorView.Split && Shown( BookSide.Original ) == EditorView.Code, "The panes do not keep independent modes" );
        Check( Enum.GetValues<EditorView>().All( view => AutomationProperties.GetName( Mode( BookSide.Revision, view ) ) is { Length: > 0 } ), "A pane mode has no accessible name" );
        // The editing workspace keeps the same three icons in its single pane header, exactly one of them checked.
        Execute( studio, "mode-edit" );
        Settle( studio );
        Choose( BookSide.Revision, EditorView.Code );
        Check( Shown( BookSide.Revision ) == EditorView.Code && studio.State.Editor == EditorView.Code, "The editing pane did not switch from its own header" );
        Choose( BookSide.Revision, EditorView.Design );
        Check( Shown( BookSide.Revision ) == EditorView.Design && Enum.GetValues<EditorView>().Count( view => Mode( BookSide.Revision, view ).IsChecked == true ) == 1,
            "The editing pane shows more than one mode as chosen" );
        Check( booksPreserved(), "Switching a pane mode changed a book" );
        studio.CloseTestSession();
        return;

        ToggleButton Mode( BookSide side, EditorView view ) => studio.GetVisualDescendants()
            .OfType<ToggleButton>()
            .Single( button => button.Name == $"Studio{side}Mode{view}" );

        EditorView Shown( BookSide side ) => Enum.GetValues<EditorView>().Single( view => Mode( side, view ).IsChecked == true );

        void Choose( BookSide side, EditorView view )
        {
            Mode( side, view ).RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
            PumpCommand( studio );
            Settle( studio );
        }
    } );

    // #647, #646 and #354: status buttons use the same router as the View ribbon.
    // One click must not run a synchronous toggle twice, or offer an absent panel.
    private void StatusIssueToggle() => Test( "A status click toggles the installed Issues panel exactly once",
        () =>
    {
        var studio = OpenRevision( NavigationBook() );
        var button = Find<Button>( studio, "StudioStatusIssues" );
        var dock = studio.ToolDock!;
        Check( dock.IsHidden( "issues" ) );
        button.RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
        PumpCommand( studio );
        Settle( studio );
        Check( dock.IsSelected( "issues" ) && !dock.IsHidden( "issues" ) );
        button.RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
        PumpCommand( studio );
        Settle( studio );
        Check( dock.IsHidden( "issues" ) );
        studio.CloseTestSession();
    } );

    // #647 and #412: an edition may omit the language field. An extra comparison-only field
    // precedes the built-in progress and disappears with its divider on returning to Edit.
    private void StatusProviderChecks() => Test( "Registered status fields follow the current workspace and hide their own divider",
        () =>
    {
        const string id = "ComparisonContext";
        var studio = OpenComposedStudio( services =>
        {
            services.Remove( services.Single( entry => entry.ImplementationInstance is StatusContribution { Id: "StudioStatusLanguage" } ) );
            services.AddSingleton( new StatusContribution( id, StatusPosition.BeforeMessage, 5, StudioClasses.Muted,
                context => context.Progress is null ? null : UiText.Compare ) );
        } );
        Check( studio.FindControl<TextBlock>( "StudioStatusLanguage" ) is null );
        var label = Find<TextBlock>( studio, id );
        var reviewed = Find<TextBlock>( studio, "StudioStatusReviewed" );
        var panel = ( Grid ) label.Parent!;
        var divider = panel.Children.OfType<Border>().Single( item => Grid.GetColumn( item ) == Grid.GetColumn( label ) + 1 );
        Check( Grid.GetColumn( divider ) < Grid.GetColumn( reviewed ) );
        Check( !label.IsVisible && !divider.IsVisible );
        Execute( studio, "two-way" );
        Check( label.IsVisible && label.Text == UiText.Compare );
        Check( divider.IsVisible && reviewed.IsVisible );
        Execute( studio, "mode-edit" );
        Check( !label.IsVisible && !divider.IsVisible && !reviewed.IsVisible );
    } );

    // Since 03b27e89 (Refs #354, V8.2 status bar design): save state, drafts, issues and validation are separate segments,
    // save and drafts in the accent colour and issues in the warning colour, at the status text size. The colour and size
    // check guards the regression of 6455617e (TD-30, #529), where the drafts and issues labels lost their theme classes
    // and the approved baselines of build 817 caught it.
    private void StatusSegments() => Test( "The status bar shows save state, drafts, issues and validation as separate segments and steps the zoom",
        () =>
    {
        var ( studio, code, _, start ) = OpenHelloInCode();
        var save = Find<TextBlock>( studio, "StudioStatusSaveState" );
        var drafts = Find<Button>( studio, "StudioStatusDrafts" );
        var issues = Find<Button>( studio, "StudioStatusIssues" );

        Check( save.Text == studio.SaveLabel.Text && Shown( drafts ) == UiText.Format( ShellText.StatusDraftCount, 0 ) && Shown( issues ) == UiText.Format( ShellText.StatusIssueCount, 0 ),
            "The segments do not start from the saved book: " + save.Text + ", " + Shown( drafts ) + ", " + Shown( issues ) );
        var accent = SolidColor( ( IBrush ) studio.FindResource( studio.ActualThemeVariant, "Studio.Accent" )! );
        Check( SolidColor( Caption( drafts ).Foreground ) == accent && SolidColor( save.Foreground ) == accent
               && SolidColor( Caption( issues ).Foreground ) == SolidColor( ( IBrush ) studio.FindResource( studio.ActualThemeVariant, "Studio.Warning" )! )
               && Caption( drafts ).FontSize.Equals( save.FontSize ) && Caption( issues ).FontSize.Equals( save.FontSize ),
            "The drafts and issues segments lost the status colours or size of the design" );
        Control[] order = [ save, drafts, issues, Find<Button>( studio, "StudioValidationStatus" ) ];
        var positions = order.Select( segment => segment.TranslatePoint( default, studio )!.Value.X ).ToArray();
        Check( positions.SequenceEqual( positions.Order() ) && positions.Distinct().Count() == order.Length, "The segments are not in the designed order" );

        code.Document.Insert( start, "x" );
        Dispatcher.UIThread.RunJobs();
        Pump( studio.RefreshLiveAsync() );
        Check( Shown( drafts ) == UiText.Format( ShellText.StatusDraftCount, 1 ) && save.Text == studio.SaveLabel.Text, "A draft did not reach the status segments: " + Shown( drafts ) );

        // The editor header reads title, book file, resource and edit state from the left.
        var header = SourceHeader( studio, BookSide.Revision );
        Check( header.GetVisualDescendants().OfType<TextBlock>().First().Text == DocumentSurfacesText.CurrentEpubTitle && Label( "Book" ) is { IsVisible: true } bookName && bookName.Text == studio.Session.Project.After!.Name
               && Label( "File" ).Text == "book.xhtml" && Label( "Role" ).FindAncestorOfType<Border>()!.Classes.Contains( "studio-source-badge" ),
            "The editor header does not identify the book, resource and state" );
        var paneCommands = header.GetVisualDescendants().OfType<Button>()
            .Where( button => button.Classes.Contains( "studio-pane-command" ) )
            .Select( AutomationProperties.GetName )
            .ToArray();
        Check( paneCommands.SequenceEqual( [ UiText.RibbonStartComparison, DocumentSurfacesText.MaximizeEditor ] ), "The editing header lacks its comparison and maximize commands: " + string.Join( ", ", paneCommands ) );
        Check( Left( "Book" ) < Left( "File" ) && Left( "File" ) < Left( "Role" ), "The header identity is out of order" );

        var zoom = Find<Slider>( studio, "StudioZoom" );
        var before = zoom.Value;
        var steps = studio.GetVisualDescendants().OfType<Button>().Where( button => button.Classes.Contains( "studio-status-zoom-step" ) ).ToArray();
        Check( steps.Length == 2 && steps.Select( AutomationProperties.GetName ).SequenceEqual( [ ShellText.ZoomOut, ShellText.ZoomIn ] ), "The zoom slider lacks its two named step buttons" );
        steps[ 1 ].RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
        Dispatcher.UIThread.RunJobs();
        var enlarged = zoom.Value;
        Check( enlarged > before, "Zoom in did not move the slider" );
        steps[ 0 ].RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
        Dispatcher.UIThread.RunJobs();
        Check( zoom.Value < enlarged, "Zoom out did not move the slider back: " + zoom.Value + " after " + enlarged );
        studio.CloseTestSession();
        return;

        string Shown( Button segment ) => Caption( segment ).Text!;

        TextBlock Caption( Button segment ) => ( TextBlock ) segment.Content!;

        TextBlock Label( string name ) => header.GetVisualDescendants().OfType<TextBlock>().Single( label => label.Name == "StudioRevisionSource" + name );
        double Left( string name ) => Label( name ).TranslatePoint( default, studio )!.Value.X;
    } );

    private void DockHeaders() => Test( "Side panels carry a header that names the selected panel and pins, configures and hides it",
        () =>
    {
        var ( studio, booksPreserved ) = OpenTwoNavigationBooks();
        var dock = studio.ToolDock!;

        Execute( studio, "focus-book" );
        Check( Title( "Left" ) == ControlsText.Contents && Title( "Right" ) == UiText.Inspector, $"Headers name {Title( "Left" )} and {Title( "Right" )}" );
        Execute( studio, "focus-changes" );
        Check( Title( "Left" ) == ControlsText.Changes, "The header did not follow the selected panel: " + Title( "Left" ) );

        var pin = ( ToggleButton ) Action( "Left", ShellText.PinPanel );
        Click( pin );
        Check( dock.IsPinned( "changes" ) && pin.IsChecked == true && studio.State.NavigatorPinned, "Pin did not pin the selected panel" );
        Click( pin );
        Check( !dock.IsPinned( "changes" ) && pin.IsChecked == false, "Pin did not release the selected panel" );

        Click( Action( "Left", ShellText.HidePanel ) );
        Check( dock.IsHidden( "changes" ) && Title( "Left" ) == ControlsText.Contents, "Hide did not close only the selected panel" );
        Click( Action( "Right", ShellText.HidePanel ) );
        Dispatcher.UIThread.RunJobs();
        Check( studio.State.InspectorHidden, "The Inspector header did not hide the Inspector" );
        // The status bar reports the review progress only while a comparison is open.
        var reviewed = Find<TextBlock>( studio, "StudioStatusReviewed" );
        Execute( studio, "two-way" );
        var total = Find<ListBox>( studio, "StudioChanges" ).ItemCount;
        Check( reviewed.IsVisible && reviewed.Text == UiText.Format( ReviewText.StatusReviewedOfTotal, studio.Session.Project.Reviewed.Count, total ),
            $"Review progress: {reviewed.Text} for {total} changes" );
        Execute( studio, "mode-edit" );
        Check( !reviewed.IsVisible, "The editing workspace still shows review progress" );
        Check( booksPreserved(), "Panel headers changed a book" );
        studio.CloseTestSession();
        return;

        Grid Header( string region ) => Find<Grid>( studio, $"Studio{region}DockHeader" );

        string Title( string region ) => Header( region ).GetVisualDescendants().OfType<TextBlock>().First().Text!;

        Control Action( string region, string name ) => Header( region ).GetVisualDescendants().OfType<Control>().Single( action => AutomationProperties.GetName( action ) == name );

        void Click( Control action ) => action.RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
    } );

    private void ApplicationMenuSections() => Test( "The application menu groups its commands in captioned sections beside the recent projects and files",
        () =>
    {
        var studio = OpenNavigationRevision();
        Execute( studio, "application-menu" );
        Dispatcher.UIThread.RunJobs();
        var save = studio.Commands[ "save" ].OfType<Button>().Single( button => button.Classes.Contains( "studio-application-command" ) );
        var commands = ( StackPanel ) save.Parent!;
        var captions = commands.Children.OfType<TextBlock>().Select( caption => caption.Text ).ToArray();
        string[] sections = [ ShellText.Project, ShellText.MenuSaveAndExport, ShellText.MenuSources, ShellText.MenuApplication, UiText.Workspace ];
        Check( captions.SequenceEqual( sections.Select( section => section.ToUpper( CultureInfo.CurrentUICulture ) ) ), "Menu sections: " + string.Join( ", ", captions ) );
        var offered = commands.Children.OfType<Button>().Select( row => ( string ) row.Tag! ).ToArray();
        string[] expected = [ "new-project", "open-project", "open-revision", "close-project", "save", "save-project-as", "export", "open-original", "open-pdf", "project-properties", "revert-project", "settings", "mode-compare" ];
        Check( expected.SequenceEqual( offered ), "Menu commands: " + string.Join( ", ", offered ) );
        Check( commands.Children.OfType<Button>().All( row => row.GetVisualDescendants().OfType<TextBlock>().Any( label => !string.IsNullOrEmpty( label.Text ) ) ),
            "A menu row has no label" );
        Check( save.GetVisualDescendants().OfType<TextBlock>().Count() == 2, "Save does not show its shortcut" );

        var recent = ( ( Grid ) commands.Parent! ).Children.OfType<StackPanel>().Single( column => column.Classes.Contains( "studio-application-recent" ) );
        Check( recent.Children.OfType<TextBlock>().Select( title => title.Text ).Intersect( [ ShellText.RecentProjects, ShellText.RecentFiles ] ).Count() == 2, "The recent column lacks its two lists" );
        Check( recent.TranslatePoint( default, studio )!.Value.X > commands.TranslatePoint( default, studio )!.Value.X, "Recent items are not beside the commands" );

        // A long path is trimmed inside its row; the row still names the whole path.
        KeyStroke( TopLevel.GetTopLevel( save )!, Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null );
        var folder = Path.Combine( Path.GetTempPath(), string.Join( Path.DirectorySeparatorChar, Enumerable.Repeat( "a-rather-long-folder-name", 6 ) ) );
        var project = Path.Combine( folder, "A project with a remarkably long descriptive title for its editorial review round.bookproof" );
        var epub = Path.Combine( folder, "A revision file with an equally long and descriptive name for the same round.epub" );
        studio.RecentFiles.Remember( RecentFileKind.Project, project );
        studio.RecentFiles.Remember( RecentFileKind.Revision, epub );
        Execute( studio, "application-menu" );
        Dispatcher.UIThread.RunJobs();
        studio.UpdateLayout();
        var rows = recent.Children.OfType<Button>().Where( row => row.Classes.Contains( "studio-application-recent-item" ) ).ToArray();
        Check( rows.Select( AutomationProperties.GetName ).Intersect( [ Path.GetFullPath( project ), Path.GetFullPath( epub ) ] ).Count() == 2, "Recent rows do not name their whole paths" );
        Check( rows.All( row => row.Bounds.Width <= recent.Bounds.Width + 1 && row.GetVisualDescendants().OfType<TextBlock>().All( label => label.Bounds.Right <= row.Bounds.Width + 1 ) ),
            "A long recent entry overflows its row" );
        studio.CloseTestSession();
    } );

    private void ViewDisplayChecks() => Test( "View display options are check boxes that show and change the real document display state",
        () =>
    {
        var studio = OpenNavigationRevision();
        SelectRibbonPage( studio, StudioRibbonTab.View );
        string[] options = [ "toggle-page-markers", "show-blocks", "formatting-marks", "whitespace", "show-formatting", "show-ocr-diffs" ];
        Check( options.All( id => Option( id ).GetVisualDescendants().OfType<Border>().Any( box => box.Classes.Contains( "studio-check-box" ) ) ), "A display option has no check box" );

        Check( Option( "show-blocks" ).IsChecked == studio.State.ShowBlockBoundaries && Option( "toggle-page-markers" ).IsChecked == ( studio.State.PageBreaks != PageBreakDisplay.Hidden ),
            "The check boxes do not start from the document state" );
        var blocks = studio.State.ShowBlockBoundaries;
        Execute( studio, "show-blocks" );
        Check( studio.State.ShowBlockBoundaries == !blocks && Option( "show-blocks" ).IsChecked == !blocks, "Block boundaries did not follow its command" );
        Execute( studio, "toggle-page-markers" );
        Check( Option( "toggle-page-markers" ).IsChecked == ( studio.State.PageBreaks != PageBreakDisplay.Hidden ), "Page markers show a stale state" );

        Check( Shown( UiText.ApplicationTheme ) == UiText.Caption( StudioAppearance.Current ), "The application theme choice does not show the theme in use: " + Shown( UiText.ApplicationTheme ) );
        // The theme gallery draws each theme as a small workspace and marks exactly the one in use; choosing another moves the mark.
        var themes = studio.Ribbon.GetVisualDescendants().OfType<Button>().Single( trigger => trigger.Classes.Contains( "studio-choice-trigger" ) && AutomationProperties.GetName( trigger ) == UiText.ApplicationTheme );
        var before = StudioAppearance.Current;
        Check( Tiles().Length == StudioThemes.Choices.Length && Tiles().All( tile => tile.GetLogicalDescendants().OfType<Border>().Any( part => part.Classes.Contains( "studio-theme-miniature" ) ) ),
            "A theme has no miniature" );
        Check( Marked().SequenceEqual( [ StudioThemes.Choices.Single( choice => choice.Preference == before ).Command ] ), "The gallery does not mark exactly the theme in use: " + string.Join( ",", Marked() ) );
        Execute( studio, "theme-graphite" );
        Check( Marked().SequenceEqual( [ "theme-graphite" ] ) && Shown( UiText.ApplicationTheme ) == UiText.Caption( AppearancePreference.Graphite ), "Choosing a theme did not move the mark and the shown value" );
        // Issue #604 (commands no test named): the warm light theme is chosen and marked the same way.
        Execute( studio, "theme-warm-light" );
        Check( Marked().SequenceEqual( [ "theme-warm-light" ] ) && Shown( UiText.ApplicationTheme ) == UiText.Caption( AppearancePreference.WarmLight ), "Warm light was not chosen and marked" );
        Execute( studio, StudioThemes.Choices.Single( choice => choice.Preference == before ).Command );

        var reading = Shown( DocumentSurfacesText.RibbonReadingStyle );
        Execute( studio, "reading-sepia" );
        Check( Shown( DocumentSurfacesText.RibbonReadingStyle ) != reading && Shown( DocumentSurfacesText.RibbonReadingStyle ).Length > 0, "The reading style choice kept its previous value" );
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
    } );

    private void WorkspaceFocus()
    {
        Test( "Maximize editor hides every tool panel and the second use restores the exact previous layout without closing a tab",
            () =>
        {
            var ( studio, booksPreserved ) = OpenTwoNavigationBooks();
            Execute( studio, "layout-edit" );
            var body = studio.Body;
            var before = Widths();
            var tabs = studio.State.OpenDocuments.ToDictionary( entry => entry.Key, entry => entry.Value.ToArray() );
            var layout = studio.State.ToolLayout;

            Execute( studio, "maximize-editor" );
            Check( studio.EditorMaximized && Widths()[ 0 ] == 0 && Widths()[ 4 ] == 0, "Maximize left a side panel: " + string.Join( ",", Widths() ) );
            Check( ReferenceEquals( studio.State.ToolLayout, layout ), "The maximized state replaced the saved tool layout" );

            Execute( studio, "maximize-editor" );
            Check( !studio.EditorMaximized && Widths().SequenceEqual( before ), $"Restore gave {string.Join( ",", Widths() )} instead of {string.Join( ",", before )}" );
            Check( studio.State.OpenDocuments.All( entry => entry.Value.SequenceEqual( tabs[ entry.Key ] ) ), "Maximize closed or reordered a document tab" );
            Check( booksPreserved(), "Maximize changed a book" );
            studio.CloseTestSession();
            return;
            double[] Widths() => [ .. body.ColumnDefinitions.Select( column => column.Width.Value ) ];
        } );

        // #381 and #684. Both directions must stop at the end of the note list and leave the active reference selected.
        Test( "Next and previous note move across the book's note references in reading order and report the ends",
            () =>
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
            Check( At() == "r1", "Next note did not reach the first reference: " + At() );
            Execute( studio, "next-note" );
            Check( At() == "r2", "Next note did not reach the second reference: " + At() );
            Execute( studio, "next-note" );
            Check( At() == "r2" && studio.GlobalStatus.Text == NavigationText.NoNextNote, "The end of the notes was not reported: " + studio.GlobalStatus.Text );
            Execute( studio, "previous-note" );
            Check( At() == "r1", "Previous note did not return to the first reference: " + At() );
            Check( Preserved( studio.Session.Project.After!, baseline ) && code.Text.Contains( "First note", StringComparison.Ordinal ), "Note navigation changed the book" );
            return;

            string? At() => studio.State.ViewFor( BookSide.Revision, "book.xhtml" ).Position?.ElementId;
        } );

        // #573 and #647: after a wide layout hides More groups, Avalonia would measure that hidden button at zero.
        Test( "A ribbon reserves the same More groups space after widening and narrowing again",
            () =>
        {
            var studio = OpenRevision( Sample( "revision.epub" ) );
            var strip = ( RibbonStrip ) SelectRibbonPage( studio, StudioRibbonTab.Home ).Content!;
            var narrow = new Size( 360, double.PositiveInfinity );
            strip.Measure( narrow );
            var button = strip.OverflowButton;
            Check( button is { IsVisible: true, DesiredSize.Width: > 0 } );
            var width = strip.DesiredSize.Width;
            var moved = strip.OverflowGroups.ToArray();
            Check( moved.Length > 0 );
            strip.Measure( Size.Infinity );
            Check( !button!.IsVisible && strip.OverflowGroups.Count == 0 );
            strip.Measure( narrow );
            Check( button.IsVisible && Math.Abs( strip.DesiredSize.Width - width ) < 1 && strip.OverflowGroups.SequenceEqual( moved ),
                "The second narrow layout forgot the width of More groups" );
        } );

        // The complete caption check introduced in e52ca3fb still applies to #647's shared layout decisions.
        Test( "A collapsed ribbon group shows its whole caption",
            () =>
        {
            var studio = OpenRevision( Sample( "revision.epub" ) );
            ResizeStudio( studio, 480 );
            var strip = ( RibbonStrip ) SelectRibbonPage( studio, StudioRibbonTab.Home ).Content!;
            var collapsed = strip.Children.OfType<RibbonGroup>().Where( group => group.Size == RibbonGroupSize.Collapsed ).ToArray();
            Check( collapsed.Length > 0, "No Home group collapses at 480 DIP" );
            foreach ( var group in collapsed )
            {
                var caption = group.GetVisualDescendants().OfType<TextBlock>().Single();
                Check( caption.Text == AutomationProperties.GetName( group ) && caption.TextTrimming == TextTrimming.None && caption.TextLayout.TextLines.All( line => !line.HasCollapsed ),
                    "A collapsed group truncates its caption: " + caption.Text );
            }
        } );
    }

    // Issue #354/#355 (References ribbon, commit 941f04da): the V8.2 groups and the tracked notice of each missing command. Issue #392
    // (citation style selector, then the same settings command in the inherited References ribbon) moved citation-style and then
    // Bibliography settings out of the gaps, so the References ribbon has no tracked notice left and Settings opens its own dialog.
    private void ReferencesRibbon() => Test( "References groups notes, citations, bibliography, navigation, captions and Zotero and Bibliography settings opens its dialog",
        () =>
    {
        var studio = OpenRevision( Sample( "revision.epub" ) );
        studio.ActivateBookSource( BookSide.Revision, "book.xhtml" );
        Execute( studio, "view-design" );
        ResizeStudio( studio, 1440 );
        var initial = Snapshot( studio.Session.Project.After! );
        var version = studio.Session.ChangeVersion;

        var references = ( RibbonStrip ) SelectRibbonPage( studio, StudioRibbonTab.References ).Content!;
        string[] groups = [ NavigationText.RibbonNotes, UiText.RibbonCitations, UiText.RibbonBibliography, ReadingText.RibbonNavigation, UiText.RibbonCaptionsAndIndex, UiText.RibbonZotero ];
        Check( references.Children.OfType<RibbonGroup>().Select( AutomationProperties.GetName ).SequenceEqual( groups ), "References groups differ from V8.2" );
        // #675, #687. Build 2456 hid every Zotero action behind a menu at the approved 1440 DIP width.
        var zotero = references.Children.OfType<RibbonGroup>().Single( group => AutomationProperties.GetName( group ) == UiText.RibbonZotero );
        Check( zotero.Size != RibbonGroupSize.Collapsed, "The Zotero group collapsed at 1440 DIP" );

        // Existing note, navigation and index commands moved here with their identities; Insert keeps content, structure and links.
        string[] moved = [ "insert-footnote", "insert-endnote", "toc", "generate-toc", "insert-cross-reference", "insert-caption", "insert-index-entry" ];
        Check( moved.All( id => studio.Commands[ id ].Any( control => control.GetVisualAncestors().Contains( references ) ) ), "A moved command is not placed on References" );
        var insert = ( RibbonStrip ) SelectRibbonPage( studio, StudioRibbonTab.Insert ).Content!;
        Check( insert.Children.OfType<RibbonGroup>().Select( AutomationProperties.GetName ).SequenceEqual( [ UiText.Content, UiText.Structure, UiText.RibbonLinks ] ),
            "Insert groups differ from V8.2" );

        var ( settings, closing ) = OpenViewDialog<BibliographySettingsDialog>( studio, "bibliography-settings" );
        Check( studio.Commands[ "bibliography-settings" ].Any( control => control.GetVisualAncestors().Contains( references ) ) && settings.Title == UiText.RibbonBibliographySettings,
            "Bibliography settings is not a References command with its own dialog" );
        InvokeTextDialogButton( settings, ControlsText.Cancel, closing );

        Check( Preserved( studio.Session.Project.After!, initial ) && studio.Session.ChangeVersion == version, "A placeholder changed the book" );
        studio.CloseTestSession();
    } );
}
