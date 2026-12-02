using Avalonia.Automation;
using BookProof.App.Shell.Ribbon;

internal sealed partial class GuiSuite
{
    private void HeaderLayoutPicker() => Test( "The header layout picker names the active layout, offers every preset and replaces the View workspace group",
        () =>
    {
        var studio = OpenBooks( NavigationBook(), NavigationBook() );
        ResizeStudio( studio, 1440 );
        var picker = studio.GetVisualDescendants().OfType<Button>().Single( button => button.Classes.Contains( "studio-layout-picker" ) );
        string Shown() => picker.GetVisualDescendants().OfType<TextBlock>().Single().Text!;

        Execute( studio, "layout-edit" );
        Check( Shown() == UiText.RibbonEditing && AutomationProperties.GetName( picker ) == UiText.RibbonLayoutPreset, "The picker does not name the editing layout: " + Shown() );
        var offered = ( ( MenuFlyout ) picker.Flyout! ).Items.OfType<MenuItem>().Select( item => ( string ) item.Tag! ).ToArray();
        string[] presets = [ "layout-edit", "layout-reading", "layout-source", "layout-proofreading", "layout-compare", "layout-pdf", "layout-validation", "layout-save", "layout-reset", "tool-docking" ];
        Check( presets.All( offered.Contains ), "The picker lacks a layout command: " + string.Join( ", ", presets.Except( offered ) ) );

        Execute( studio, "layout-compare" );
        Check( Shown() == UiText.Compare, "The picker kept the previous layout name: " + Shown() );
        Execute( studio, "layout-edit" );
        Check( Shown() == UiText.RibbonEditing );

        var view = ( RibbonStrip ) SelectRibbonPage( studio, StudioRibbonTab.View ).Content!;
        Check( view.Children.OfType<RibbonGroup>().All( group => AutomationProperties.GetName( group ) != UiText.Workspace ), "View still duplicates the workspace layouts" );

        ResizeStudio( studio, 800 );
        Check( picker.IsEffectivelyVisible && !picker.GetVisualDescendants().OfType<TextBlock>().Single().IsVisible, "A narrow header does not reduce the picker to its icon" );
        studio.CloseTestSession();
    } );

    private void ContextualCompareTab() => Test( "The Compare tab exists only in the comparison workspace and Start comparison opens it without changing the books",
        () =>
    {
        var studio = OpenBooks( NavigationBook(), NavigationBook() );
        ResizeStudio( studio, 1440 );
        var original = Snapshot( studio.Session.Project.Before! );
        var revision = Snapshot( studio.Session.Project.After! );
        var compare = studio.Ribbon.Items.OfType<TabItem>().Single( tab => Equals( tab.Tag, StudioRibbonTab.Compare ) );

        Execute( studio, "mode-edit" );
        Check( !compare.IsVisible && studio.State.RibbonTab != StudioRibbonTab.Compare, "Compare stays in the header of the editing workspace" );
        var view = ( RibbonStrip ) SelectRibbonPage( studio, StudioRibbonTab.View ).Content!;
        Check( studio.Commands[ "mode-compare" ].Any( control => control.GetVisualAncestors().Contains( view ) ), "View has no Start comparison command" );

        Execute( studio, "mode-compare" );
        Check( compare.IsVisible && studio.State.Mode == WorkMode.Compare && studio.State.RibbonTab == StudioRibbonTab.Compare, "Start comparison did not open the Compare tab" );
        SelectRibbonPage( studio, StudioRibbonTab.Home );
        Check( compare.IsVisible, "Compare left the header when another tab was selected" );

        Execute( studio, "mode-edit" );
        Check( !compare.IsVisible, "Compare stays after the explicit return to the editor" );
        Check( Preserved( studio.Session.Project.Before!, original ) && Preserved( studio.Session.Project.After!, revision ), "Switching workspaces changed a book" );
        studio.CloseTestSession();
    } );

    private void PaneEditorModes() => Test( "Each textual pane switches Code, Split and Design from its own header without changing the other pane or its draft",
        () =>
    {
        var studio = OpenBooks( NavigationBook(), NavigationBook() );
        ResizeStudio( studio, 1440 );
        Execute( studio, "two-way" );
        studio.ActivateBookSource( BookSide.Revision, "book.xhtml" );
        Execute( studio, "view-design" );
        var original = Snapshot( studio.Session.Project.Before! );
        var revision = Snapshot( studio.Session.Project.After! );

        Avalonia.Controls.Primitives.ToggleButton Mode( BookSide side, EditorView view ) => studio.GetVisualDescendants()
            .OfType<Avalonia.Controls.Primitives.ToggleButton>()
            .Single( button => button.Name == $"Studio{side}Mode{view}" );
        EditorView Shown( BookSide side ) => Enum.GetValues<EditorView>().Single( view => Mode( side, view ).IsChecked == true );
        void Choose( BookSide side, EditorView view )
        {
            Mode( side, view ).RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
            Pump( studio.CommandTask );
            Settle( studio );
        }

        var revisionBefore = Shown( BookSide.Revision );
        Choose( BookSide.Original, EditorView.Code );
        Check( Shown( BookSide.Original ) == EditorView.Code, "The Original pane did not switch to Code: " + Shown( BookSide.Original ) );
        Check( Shown( BookSide.Revision ) == revisionBefore, "Switching the Original pane changed the Revision pane" );
        Check( studio.State.ActiveSide == BookSide.Original, "The pane whose mode was chosen did not become active" );

        Choose( BookSide.Revision, EditorView.Split );
        Check( Shown( BookSide.Revision ) == EditorView.Split && Shown( BookSide.Original ) == EditorView.Code, "The panes do not keep independent modes" );
        Check( Enum.GetValues<EditorView>().All( view => AutomationProperties.GetName( Mode( BookSide.Revision, view ) ) is { Length: > 0 } ), "A pane mode has no accessible name" );
        Check( Preserved( studio.Session.Project.Before!, original ) && Preserved( studio.Session.Project.After!, revision ), "Switching a pane mode changed a book" );
        studio.CloseTestSession();
    } );

    private void ReferencesRibbon() => Test( "References groups notes, citations, bibliography, navigation, captions and Zotero and names the tracked issue of each missing command",
        () =>
    {
        var studio = OpenRevision( Sample( "revision.epub" ) );
        studio.ActivateBookSource( BookSide.Revision, "book.xhtml" );
        Execute( studio, "view-design" );
        ResizeStudio( studio, 1440 );
        var initial = Snapshot( studio.Session.Project.After! );
        var version = studio.Session.ChangeVersion;

        var references = ( RibbonStrip ) SelectRibbonPage( studio, StudioRibbonTab.References ).Content!;
        string[] groups = [ UiText.RibbonNotes, UiText.RibbonCitations, UiText.RibbonBibliography, UiText.RibbonNavigation, UiText.RibbonCaptionsAndIndex, UiText.RibbonZotero ];
        Check( references.Children.OfType<RibbonGroup>().Select( group => AutomationProperties.GetName( group ) ).SequenceEqual( groups ), "References groups differ from V8.2" );

        // Existing note, navigation and index commands moved here with their identities; Insert keeps content, structure and links.
        string[] moved = [ "insert-footnote", "insert-endnote", "toc", "generate-toc", "insert-cross-reference", "insert-caption", "insert-index-entry" ];
        Check( moved.All( id => studio.Commands[ id ].Any( control => control.GetVisualAncestors().Contains( references ) ) ), "A moved command is not placed on References" );
        var insert = ( RibbonStrip ) SelectRibbonPage( studio, StudioRibbonTab.Insert ).Content!;
        Check( insert.Children.OfType<RibbonGroup>().Select( group => AutomationProperties.GetName( group ) ).SequenceEqual( [ UiText.Content, UiText.Structure, UiText.RibbonLinks ] ),
            "Insert groups differ from V8.2" );

        ( string Command, string Title, int Issue )[] missing =
        [
            ( "next-note", UiText.RibbonNextNote, 381 ),
            ( "show-notes", UiText.RibbonShowNotes, 382 ),
            ( "citation-library", UiText.RibbonZoteroLibrary, 387 ),
            ( "citation-style", UiText.RibbonCitationStyle, 392 ),
            ( "zotero-connect", UiText.RibbonConnectZotero, 384 )
        ];
        foreach ( var ( command, title, issue ) in missing )
        {
            var running = studio.ExecuteAsync( command );
            WaitForUi( () => running.IsCompleted || studio.OwnedWindows.OfType<RibbonNoticeDialog>().Any() );
            var notice = studio.OwnedWindows.OfType<RibbonNoticeDialog>().Single();
            var expected = UiText.Format( UiText.FeatureNotImplementedDetail, title, issue );
            Check( notice.GetVisualDescendants().OfType<TextBlock>().Any( text => text.Text == expected ), command + " does not name its tracked issue" );
            notice.Close();
            Pump( running );
        }

        Check( Preserved( studio.Session.Project.After!, initial ) && studio.Session.ChangeVersion == version, "A placeholder changed the book" );
        studio.CloseTestSession();
    } );
}
