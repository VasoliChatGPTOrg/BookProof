using System.Globalization;
using Avalonia.Automation;
using Avalonia.Controls.Primitives;
using Avalonia.LogicalTree;
using Vipl.BookProof.EpubNavigation;
using Vipl.BookProof.Formatting.Localization;
using Vipl.BookProof.Ribbon;

namespace Vipl.BookProof.App.Tests;

public sealed partial class NavigationChecks
{
    // #709. The V18 Structure page separates table-of-contents navigation from package resources.
    [ AvaloniaFact( DisplayName = "Structure opens the book contents and resources through distinct ribbon buttons" ) ]
    public void StructureBookViews()
    {
        var studio = OpenRevision( NavigationBook() );
        Execute( studio, "workspace-structure" );
        SelectRibbonPage( studio, StudioRibbonTab.Structure );
        var list = Find<ListBox>( studio, "StudioContentsList" );
        var tree = Find<TreeView>( studio, "StudioBookTree" );
        ClickCommandButton( studio, "focus-book", StudioRibbonTab.Structure );
        Pump( studio.WhenIdleAsync() );
        Assert.True( tree.IsEffectivelyVisible && !list.IsEffectivelyVisible );
        ClickCommandButton( studio, "book-contents", StudioRibbonTab.Structure );
        Pump( studio.WhenIdleAsync() );
        Assert.True( list.IsEffectivelyVisible && !tree.IsEffectivelyVisible );
        studio.CloseTestSession();
    }

    // #649: host the same dialog in the shared view adapter and retain the original interaction and layout checks.
    [ AvaloniaFact( DisplayName = "The book panel separates reading contents from resources, marks only the active document and navigates without touching drafts" ) ]
    public void BookContentsPanel()
    {
        var book = TwoChapterBook( "<h1>Same</h1><p>hello</p><h2 id='deep'>Deep</h2>", "<h1>Same</h1><p>Two</p>" );
        var studio = OpenRevision( book );
        var list = Find<ListBox>( studio, "StudioContentsList" );
        var tree = Find<TreeView>( studio, "StudioBookTree" );
        var contentsView = Find<ToggleButton>( studio, "StudioBookContentsView" );
        var resourcesView = Find<ToggleButton>( studio, "StudioBookResourcesView" );

        var expected = BookContents.Read( studio.Session.Project.After! );
        Assert.True( expected.Length > 1 && Targets().Select( target => ( target.Label, target.Location.Path, target.Location.ElementId ) ).SequenceEqual( expected.Select( entry => ( entry.Label, entry.Path, entry.ElementId ) ) ),
            "The panel does not list the book's reading contents: " + string.Join( "; ", Targets().Select( target => target.Label ) ) );
        var documents = studio.Session.Project.After!.Documents.Select( document => document.Path ).ToHashSet();
        Assert.True( Targets().All( target => target.Location.Side == BookSide.Revision && documents.Contains( target.Location.Path ) ), "A package resource poses as contents" );
        Assert.True( contentsView.IsChecked == true && list.IsEffectivelyVisible && !tree.IsEffectivelyVisible && AutomationProperties.GetName( list ) == ControlsText.Contents,
            "The contents are not the panel's first view" );
        Assert.True( MarkedPath() == studio.State.ActivePath, $"The marked entry {MarkedPath()} is not the active document {studio.State.ActivePath}" );

        // A draft in the first chapter survives going to the second one through the contents.
        var draft = DraftBefore( studio, "hello", "x" );
        var second = list.Items.OfType<ListBoxItem>().First( item => ( ( ContentsTarget ) item.Tag! ).Location.Path == "second.xhtml" );
        list.SelectedItem = second;
        Dispatcher.UIThread.RunJobs();
        Pump( studio.RefreshLiveAsync() );
        Assert.True( studio.State.ActivePath == "second.xhtml" && MarkedPath() == "second.xhtml", "The contents did not open the chosen chapter: " + studio.State.ActivePath + " · " + studio.GlobalStatus.Text );
        Assert.True( studio.Session.Open( BookSide.Revision, "book.xhtml" ).Draft == draft && studio.Session.Open( BookSide.Revision, "book.xhtml" ).Modified, "Navigating by contents lost a draft" );
        Assert.True( Targets().Count( target => target.Location.Path == MarkedPath() && ReferenceEquals( list.SelectedItem, list.Items.OfType<ListBoxItem>().First( item => ReferenceEquals( item.Tag, target ) ) ) ) == 1,
            "More than one entry stands for the active document" );

        // The resources are the other view; its command shows it and the contents command returns.
        Execute( studio, "focus-book" );
        Assert.True( resourcesView.IsChecked == true && contentsView.IsChecked == false && tree.IsEffectivelyVisible && !list.IsEffectivelyVisible, "The resources command did not show the resources" );
        Assert.True( ( tree.SelectedItem as TreeViewItem )?.Tag is DocumentLocation { Path: "second.xhtml", Side: BookSide.Revision }, "The resources select something other than the focused document" );
        Execute( studio, "book-contents" );
        Assert.True( contentsView.IsChecked == true && list.IsEffectivelyVisible && !tree.IsEffectivelyVisible, "The contents command did not return to the contents" );
        studio.CloseTestSession();
        return;

        ContentsTarget[] Targets() => [ .. list.Items.OfType<ListBoxItem>().Select( item => ( ContentsTarget ) item.Tag! ) ];

        string? MarkedPath() => ( ( list.SelectedItem as ListBoxItem )?.Tag as ContentsTarget )?.Location.Path;
    }

    [ AvaloniaFact( DisplayName = "Reading contents move by keyboard and list the book of the active source in a comparison" ) ]
    public void BookContentsKeyboardAndCompare()
    {
        var ( studio, booksPreserved ) = OpenTwoNavigationBooks();
        var list = Find<ListBox>( studio, "StudioContentsList" );
        var caption = Find<TextBlock>( studio, "StudioContentsBook" );

        Execute( studio, "book-contents" );
        Assert.True( list.IsKeyboardFocusWithin, "The contents command did not focus the contents" );
        var first = Marked();
        Assert.True( first is not null && Sides().SequenceEqual( [ BookSide.Revision ] ), "The editing workspace does not list the revision's contents" );
        KeyStroke( studio, Key.Down, RawInputModifiers.None, PhysicalKey.ArrowDown, null );
        Dispatcher.UIThread.RunJobs();
        Pump( studio.RefreshLiveAsync() );
        var next = Marked();
        Assert.True( next is not null, "Down left no entry marked: " + studio.State.ActivePath );
        Assert.True( !Equals( next.Location, first.Location ) && studio.State.ActivePath == next.Location.Path,
            $"Down did not open the next entry: {next.Label} · {studio.State.ActivePath}" );

        // A comparison lists the contents of the source being read, named by its file.
        Execute( studio, "two-way" );
        Settle( studio );
        var original = studio.Session.Project.Before!;
        studio.ActivateBookSource( BookSide.Original, original.Documents[ 0 ].Path );
        Pump( studio.RefreshLiveAsync() );
        var originalCaption = original.Name.ToUpper( CultureInfo.CurrentUICulture );
        Assert.True( Sides().SequenceEqual( [ BookSide.Original ] ) && caption.Text == originalCaption && Marked()?.Location.Path == studio.State.ActivePath,
            $"The comparison does not list the active source: {caption.Text} · {string.Join( ",", Sides() )}" );
        Assert.True( booksPreserved(), "Reading contents changed a book" );
        studio.CloseTestSession();
        return;

        ContentsTarget? Marked() => ( list.SelectedItem as ListBoxItem )?.Tag as ContentsTarget;

        BookSide[] Sides() => [ .. list.Items.OfType<ListBoxItem>().Select( item => ( ( ContentsTarget ) item.Tag! ).Location.Side ).Distinct() ];
    }

    [ AvaloniaFact( DisplayName = "Reading contents filter with ancestors, show the path to the entry, mark a missing target, say when headings stand in and go back and forward without touching drafts" ) ]
    public void BookContentsNavigation()
    {
        const string nested = "<html xmlns='http://www.w3.org/1999/xhtml' xmlns:epub='http://www.idpf.org/2007/ops'><head><title>Contents</title></head><body><nav epub:type='toc' id='contents'><ol>"
            + "<li><a href='book.xhtml'>Opening</a><ol><li><a href='book.xhtml#deep'>Deep water</a></li><li><a href='book.xhtml#gone'>Lost place</a></li></ol></li>"
            + "<li><a href='second.xhtml'>Closing</a></li></ol></nav></body></html>";
        var book = TwoChapterBook( "<h1>Opening</h1><p>hello</p><h2 id='deep'>Deep water</h2>", "<h1>Closing</h1><p>Two</p>" );
        Pump( book.ReplaceDocumentSourceAsync( "nav.xhtml", nested ) );
        var studio = OpenRevision( book );
        var baseline = Snapshot( studio.Session.Project.After! );
        var list = Find<ListBox>( studio, "StudioContentsList" );
        var filter = Find<TextBox>( studio, "StudioContentsFilter" );
        var breadcrumb = Find<TextBlock>( studio, "StudioContentsBreadcrumb" );
        var source = Find<TextBlock>( studio, "StudioContentsSource" );

        var missing = UiText.Format( NavigationText.ContentsMissingAnchor, "Lost place" );
        Assert.True( Labels().SequenceEqual( [ "Opening", "Deep water", missing, "Closing" ] ), "Listed contents: " + string.Join( "; ", Labels() ) );
        Assert.False( source.IsVisible, "A book with a table of contents says its headings stand in" );
        Assert.True( studio.CommandUnavailable( "contents-back" ) == NavigationText.NoEarlierContentsPlace && studio.CommandUnavailable( "contents-forward" ) == NavigationText.NoLaterContentsPlace, "The history offers a place before anything was visited" );
        Assert.True( studio.SearchCommandsFor( "contents-back" ).Any() && studio.SearchCommandsFor( "contents-forward" ).Any(), "The history commands are not in Search Everywhere" );

        // Filtering keeps the match with the entry it stands under and neither navigates nor edits.
        var draft = DraftBefore( studio, "hello", "x" );
        var active = studio.State.ActivePath;
        Type( "deep" );
        Assert.True( Labels().SequenceEqual( [ "Opening", "Deep water" ] ) && studio.State.ActivePath == active, "Filtered contents: " + string.Join( "; ", Labels() ) );
        Type( "nothing like it" );
        Assert.True( Rows().Length == 0 && studio.State.ActivePath == active, "A filter without matches lists entries or navigated" );
        Type( "" );
        Assert.True( Rows().Length == 4, "Clearing the filter did not restore the contents" );

        // Going to a nested entry names the path to it; Back returns through the visited places and Forward repeats them.
        Go( "Deep water" );
        Assert.True( breadcrumb is { IsVisible: true, Text: "Opening › Deep water" }, "Breadcrumb: " + breadcrumb.Text );
        Go( "Closing" );
        Assert.True( studio.State.ActivePath == "second.xhtml" && studio.CommandUnavailable( "contents-back" ) is null && studio.CommandUnavailable( "contents-forward" ) is not null, "The history did not record the visited places: " + studio.GlobalStatus.Text );
        Execute( studio, "contents-back" );
        Pump( studio.RefreshLiveAsync() );
        Assert.True( studio.State.ActivePath == "book.xhtml" && studio.State.ViewFor( BookSide.Revision, "book.xhtml" ).Position?.ElementId == "deep", "Back did not return to the earlier entry: " + studio.State.ActivePath );
        Assert.True( studio.CommandUnavailable( "contents-forward" ) is null, "Forward is not offered after Back" );
        Execute( studio, "contents-forward" );
        Pump( studio.RefreshLiveAsync() );
        Assert.True( studio.State.ActivePath == "second.xhtml" && studio.CommandUnavailable( "contents-forward" ) == NavigationText.NoLaterContentsPlace, "Forward did not return to the later entry" );
        Assert.True( DraftAndBookKept( studio, draft, baseline ), "Contents navigation changed a draft or the book" );
        studio.CloseTestSession();

        // A book whose navigation lists nothing is read by its headings, and the panel says so.
        var unlisted = TwoChapterBook( "<h1>Opening</h1><h2>Deep water</h2>", "<h1>Closing</h1>" );
        Pump( unlisted.ReplaceDocumentSourceAsync( "nav.xhtml", "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Contents</title></head><body><p>None</p></body></html>" ) );
        var fallback = OpenRevision( unlisted );
        var note = Find<TextBlock>( fallback, "StudioContentsSource" );
        Assert.True( note.IsVisible && note.Text == NavigationText.ContentsFromHeadings, "The heading fallback is not named" );
        // #521: the German note ended in an ellipsis before it said that the book has no table of contents.
        note.Measure( new( 120, double.PositiveInfinity ) );
        Assert.True( note.TextLayout.TextLines is { Count: > 1 } lines && lines.All( line => !line.HasCollapsed ), "A narrow panel cuts the note about the headings" );
        Assert.True( Find<ListBox>( fallback, "StudioContentsList" ).Items.OfType<ListBoxItem>().Any( row => ( ( ContentsTarget ) row.Tag! ).Label == "Deep water" ), "The headings are not listed as contents" );
        fallback.CloseTestSession();
        return;

        ListBoxItem[] Rows() => [ .. list.Items.OfType<ListBoxItem>() ];

        // #414 put the mark that folds a branch in front of the label.
        string[] Labels() => [ .. Rows().Select( row => row.GetLogicalDescendants().OfType<TextBlock>().Single().Text! ) ];

        ListBoxItem Row( string label ) => Rows().Single( row => ( ( ContentsTarget ) row.Tag! ).Label == label );

        void Type( string text )
        {
            filter.Text = text;
            Dispatcher.UIThread.RunJobs();
        }

        void Go( string label )
        {
            list.SelectedItem = Row( label );
            Dispatcher.UIThread.RunJobs();
            Pump( studio.RefreshLiveAsync() );
        }
    }

    // Issue #374: the Home quick gallery shares the Styles gallery; a focused card previews its style without editing, the
    // preview rolls back when the gallery closes, and a chosen card applies the style. Issue #501 (TD-54): the first opening
    // does not use the gallery's panel, so only the second opening declares it.
    [ AvaloniaFact( DisplayName = "The Home quick gallery previews a style without editing, rolls the preview back and applies the chosen style like the Styles gallery" ) ]
    public void HomeQuickStyleGallery()
    {
        var studio = OpenRevision( Sample( "revision.epub" ) );
        studio.SelectParagraph( studio.Session.Open( BookSide.Revision, "book.xhtml" ), 1 );
        var ( home, expanded, _ ) = ExpandHomeStyleGallery( studio );
        var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
        expanded.Hide();
        Dispatcher.UIThread.RunJobs();
        var quick = ( Control ) Find<ContentControl>( studio, "StudioQuickStyleGallery" ).Content!;
        var cards = quick.GetLogicalDescendants().OfType<Button>().Where( card => card.Classes.Contains( "studio-style-card" ) ).ToArray();
        var viewport = cards[ 0 ].FindAncestorOfType<ScrollViewer>()!;
        Assert.True( home.GetVisualDescendants().Contains( viewport ) && viewport.Bounds.Width == StudioLayout.Number( "StyleGallery.Quick.Width", studio ), "Home does not show the quick gallery at its whole-card width" );

        var size = Paragraph().FontSize;
        var draft = buffer.Draft;
        ( _, expanded, var panel ) = ExpandHomeStyleGallery( studio );
        var heading = panel.GetLogicalDescendants().OfType<Button>().Single( card => card.Tag as string == "select-style:heading-2" );
        Assert.True( heading.Focus(), "A gallery card cannot take the focus" );
        Dispatcher.UIThread.RunJobs();
        Assert.True( Paragraph().FontSize > size && buffer.Draft == draft && !buffer.Modified, "The preview did not show on the paragraph or it edited the document" );
        expanded.Hide();
        Dispatcher.UIThread.RunJobs();
        Assert.True( Paragraph().FontSize == size && buffer.Draft == draft, "Closing the gallery without a choice left the preview" );

        // The quick card applies the same command as the Styles gallery card.
        cards.Single( card => studio.Commands[ "select-style:heading-2" ].Contains( card ) ).RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
        PumpCommand( studio );
        Assert.True( studio.Session.Open( BookSide.Revision, "book.xhtml" ).Draft.Contains( "bp-heading-2", StringComparison.Ordinal ), "The quick gallery did not apply the style: " + studio.GlobalStatus.Text );
        SelectRibbonPage( studio, StudioRibbonTab.Styles );
        Assert.True( StyleGalleryCard( studio, "heading-2" ).Classes.Contains( "selected" ), "The Styles gallery does not show the style applied from Home" );
        studio.CloseTestSession();
        return;

        // Focusing a card of the expanded gallery previews it on the selected paragraph; closing without a choice restores it.
        SelectableTextBlock Paragraph() => studio.EditorHost.GetVisualDescendants().OfType<SelectableTextBlock>().ElementAt( 1 );
    }

    // #381 (d8117d0c) and #684. Count references across documents and report missing targets without changing drafts.
    [ AvaloniaFact( DisplayName = "Next and previous note cross spine documents in reading order, report the place and a missing note, and keep a draft" ) ]
    public void NotesAcrossResources()
    {
        var book = TwoChapterBook( "<p id='p1'>One<a id='r1' epub:type='noteref' href='#n1'>1</a> again<a id='r1b' epub:type='noteref' href='#n1'>1</a>.</p><aside id='n1' epub:type='footnote'><p>Note</p></aside>",
            "<p>Two<a id='r2' epub:type='noteref' href='book.xhtml#n1'>2</a> and lost<a id='r3' epub:type='noteref' href='#gone'>3</a> and bare<a epub:type='noteref' href='#n1'>4</a>.</p>" );
        var ( studio, draft, baseline ) = OpenWithDraft( book, "One", " " );

        // Two references to the same note are two stops; the reference without an identifier is not a stop.
        Move( "next-note", "book.xhtml", "r1", 1 );
        Move( "next-note", "book.xhtml", "r1b", 2 );
        Move( "next-note", "second.xhtml", "r2", 3 );
        Assert.True( studio.GlobalStatus.Text == UiText.Format( NavigationText.NotePlace, 3, 4 ), "A note in another document was reported as missing: " + studio.GlobalStatus.Text );
        Move( "next-note", "second.xhtml", "r3", 4 );
        Assert.True( studio.GlobalStatus.Text!.EndsWith( NavigationText.NoteTargetMissing, StringComparison.Ordinal ), "The missing note was not named: " + studio.GlobalStatus.Text );
        NavigateTo( studio, "next-note", "second.xhtml", "r3", NavigationText.NoNextNote, stays: true );
        Move( "previous-note", "second.xhtml", "r2", 3 );
        Move( "previous-note", "book.xhtml", "r1b", 2 );
        Assert.True( DraftAndBookKept( studio, draft, baseline ), "Note navigation changed a draft or the book" );
        studio.CloseTestSession();
        return;

        void Move( string command, string path, string id, int place ) => NavigateTo( studio, command, path, id, UiText.Format( NavigationText.NotePlace, place, 4 ) );
    }

    [ AvaloniaFact( DisplayName = "Named layouts are saved with the preferences, listed in the picker, applied without touching drafts, protected from built-in names and managed" ) ]
    public void NamedLayoutsWorkflow()
    {
        var ( studio, booksPreserved, store, draft ) = OpenWithoutPreference( "layouts.json" );
        Execute( studio, "layout-edit" );

        // A built-in name is refused and nothing is stored.
        studio.DialogAnswers.LayoutName = _ => Task.FromResult<string?>( RibbonText.RibbonEditing );
        Execute( studio, "layout-save-as" );
        Assert.True( Saved().Length == 0 && studio.GlobalStatus.Text == ShellText.LayoutNameReserved, "A built-in layout name was accepted: " + studio.GlobalStatus.Text );

        Execute( studio, "hide-inspector" );
        LayoutNameRequest? asked = null;
        studio.DialogAnswers.LayoutName = request =>
        {
            asked = request;
            return Task.FromResult<string?>( " Quiet desk " );
        };
        Execute( studio, "layout-save-as" );
        Assert.True( asked is { Renaming: null } && asked.Reserved.Contains( RibbonText.RibbonEditing ) && Saved().SequenceEqual( [ "Quiet desk" ] ) && File.Exists( store ),
            "The layout was not saved under its trimmed name: " + studio.GlobalStatus.Text );
        Assert.True( PickerRows().SequenceEqual( [ "layout-named:Quiet desk" ] ), "The picker does not list the saved layout: " + string.Join( ", ", PickerRows() ) );

        // Applying it restores the arrangement and leaves the draft and the books alone.
        Execute( studio, "layout-reset" );
        Assert.False( studio.State.InspectorHidden, "Reset did not show the Inspector again" );
        Execute( studio, "layout-named:Quiet desk" );
        Assert.True( studio.State is { InspectorHidden: true, Mode: WorkMode.Edit } && studio.GlobalStatus.Text == UiText.Format( ShellText.NamedLayoutLoaded, "Quiet desk" ), "The saved layout was not applied: " + studio.GlobalStatus.Text );
        Assert.True( studio.Session.Open( BookSide.Revision, "book.xhtml" ).Draft == draft && booksPreserved(), "Applying a layout touched a draft or a book" );

        // Another window of the same person reads the same preferences: the layout is not part of the project.
        var other = OpenRevision( NavigationBook() );
        Assert.True( other.SavedLayoutNames().SequenceEqual( [ "Quiet desk" ] ), "Another project does not see the saved layout" );
        other.CloseTestSession();

        // Managing renames, copies and deletes; a cancelled dialog changes nothing.
        studio.DialogAnswers.ManageLayouts = _ => Task.FromResult<ImmutableArray<NamedWorkspaceLayout>?>( null );
        Execute( studio, "layout-manage" );
        Assert.True( Saved().SequenceEqual( [ "Quiet desk" ] ), "A cancelled manage dialog changed the layouts" );
        studio.DialogAnswers.ManageLayouts = request => Task.FromResult<ImmutableArray<NamedWorkspaceLayout>?>(
            NamedLayouts.Rename( NamedLayouts.Duplicate( request.Layouts, request.Reserved, "Quiet desk" ), "Quiet desk", "Evening" ) );
        Execute( studio, "layout-manage" );
        Assert.True( Saved().SequenceEqual( [ "Evening", "Quiet desk (2)" ] ), "Managed layouts: " + string.Join( ", ", Saved() ) );
        Execute( studio, "layout-named:Quiet desk" );
        Assert.True( studio.GlobalStatus.Text == UiText.Format( ShellText.LayoutNoLongerSaved, "Quiet desk" ), "A renamed layout was still applied by its old name" );

        // A damaged preferences file reads as no layouts and the next save repairs it.
        File.WriteAllText( store, "{ not json" );
        Assert.True( Saved().Length == 0 && PickerRows().Length == 0, "A damaged layout file was not read as empty" );
        studio.DialogAnswers.LayoutName = _ => Task.FromResult<string?>( "After repair" );
        Execute( studio, "layout-save-as" );
        Assert.True( Saved().SequenceEqual( [ "After repair" ] ), "Saving did not repair the damaged file" );
        File.Delete( store );
        studio.CloseTestSession();
        return;

        string[] Saved() => [ .. studio.SavedLayoutNames() ];

        string[] PickerRows() => [ .. LayoutPickerRows( studio, "studio-saved-layout" ).Select( row => ( string ) row.Tag! ) ];
    }

    [ AvaloniaFact( DisplayName = "Layout dialogs confirm only usable names, announce a replacement and edit the list only on Apply" ) ]
    public void LayoutDialogs()
    {
        var owner = OpenStudio();
        NamedWorkspaceLayout[] layouts = [ new()
        {
            Name = "Desk", Kind = WorkspaceLayoutKind.Edit
        }, new()
        {
            Name = "Wide", Kind = WorkspaceLayoutKind.Compare
        } ];
        string[] reserved = [ "Editing" ];

        var save = Track( new DialogViewWindow( new LayoutNameDialog( new( layouts, reserved ) ) ) );
        save.Show( owner );
        var name = Find<TextBox>( save, "LayoutName" );
        var confirm = Find<Button>( save, "LayoutNameConfirm" );
        var note = Find<TextBlock>( save, "LayoutNameNote" );
        Assert.False( confirm.IsEnabled, "An empty name can be confirmed" );
        Type( name, "editing" );
        Assert.True( !confirm.IsEnabled && note.Text == ShellText.LayoutNameReserved, "A built-in name can be confirmed" );
        Type( name, "desk" );
        Assert.True( confirm.IsEnabled && note.Text == ShellText.LayoutNameReplaces, "Saving over an existing layout is not announced" );
        Type( name, "New" );
        Assert.True( confirm.IsEnabled && note.Text == ShellText.LayoutNameHelp && name.MaxLength == NamedLayouts.MaximumNameLength );
        save.Close();

        var rename = Track( new DialogViewWindow( new LayoutNameDialog( new( layouts, reserved, "Desk" ) ) ) );
        rename.Show( owner );
        var renamed = Find<TextBox>( rename, "LayoutName" );
        var renameConfirm = Find<Button>( rename, "LayoutNameConfirm" );
        Assert.True( renamed.Text == "Desk" && !renameConfirm.IsEnabled, "Renaming to the same name can be confirmed" );
        Type( renamed, "wide" );
        Assert.True( !renameConfirm.IsEnabled && Find<TextBlock>( rename, "LayoutNameNote" ).Text == ShellText.LayoutNameTaken, "Renaming onto another layout can be confirmed" );
        Type( renamed, "Morning" );
        Assert.True( renameConfirm.IsEnabled );
        rename.Close();

        var manage = Track( new DialogViewWindow( new ManageLayoutsDialog( layouts, reserved, kind => kind.ToString() ) ) );
        manage.Show( owner );
        var list = Find<ListBox>( manage, "ManagedLayouts" );
        var field = Find<TextBox>( manage, "ManagedLayoutName" );
        Assert.True( list.ItemCount == 2 && !Action( "ManagedLayoutRename" ).IsEnabled && !Action( "ManagedLayoutDelete" ).IsEnabled && !field.IsEnabled, "Actions are offered without a selected layout" );
        list.SelectedIndex = 0;
        Dispatcher.UIThread.RunJobs();
        Assert.True( field.Text == "Desk" && !Action( "ManagedLayoutRename" ).IsEnabled && Action( "ManagedLayoutDuplicate" ).IsEnabled && Action( "ManagedLayoutDelete" ).IsEnabled );
        Type( field, "Editing" );
        Assert.False( Action( "ManagedLayoutRename" ).IsEnabled, "A built-in name can be given by renaming" );
        Type( field, "Bench" );
        Action( "ManagedLayoutRename" ).RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
        Action( "ManagedLayoutDuplicate" ).RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
        list.SelectedIndex = 2;
        Dispatcher.UIThread.RunJobs();
        Action( "ManagedLayoutDelete" ).RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
        Assert.True( list.Items.OfType<ListBoxItem>().Select( item => ( string ) item.Tag! ).SequenceEqual( [ "Bench", "Bench (2)" ] ) && layouts.Select( layout => layout.Name ).SequenceEqual( [ "Desk", "Wide" ] ),
            "The dialog did not edit its own copy of the list" );
        manage.Close();
        owner.CloseTestSession();
        return;

        static void Type( TextBox box, string text )
        {
            box.Text = text;
            Dispatcher.UIThread.RunJobs();
        }

        Button Action( string id ) => Find<Button>( manage, id );
    }

    [ AvaloniaFact( DisplayName = "A pinned document tab leads its strip, survives Close others, a layout switch and reopening, follows a rename and goes with a removed resource" ) ]
    public void PinnedDocumentTabs()
    {
        var studio = OpenTwoDocumentTabs();
        var baseline = Snapshot( studio.Session.Project.After! );

        Assert.True( Open().SequenceEqual( [ "book.xhtml", "second.xhtml" ] ) && !studio.State.IsPinned( BookSide.Revision, "second.xhtml" ), "The fixture does not start with two unpinned tabs" );
        Choose( "second.xhtml", DocumentSurfacesText.PinTab );
        Assert.True( Open().SequenceEqual( [ "second.xhtml", "book.xhtml" ] ) && Tab( "second.xhtml" ).Classes.Contains( "studio-pinned" ) && !Tab( "book.xhtml" ).Classes.Contains( "studio-pinned" ),
            "The pinned tab does not lead its strip with its mark: " + string.Join( ",", Open() ) );
        Assert.True( Equals( Menu( "second.xhtml", DocumentSurfacesText.PinTab, DocumentSurfacesText.UnpinTab ).Header, DocumentSurfacesText.UnpinTab ), "The pinned tab does not offer Unpin" );
        Assert.True( AutomationProperties.GetHelpText( Tab( "second.xhtml" ) )!.StartsWith( DocumentSurfacesText.PinnedTabHelpPrefix, StringComparison.Ordinal ), "The pinned tab does not say that it is pinned: " + AutomationProperties.GetHelpText( Tab( "second.xhtml" ) ) );
        Assert.True( Preserved( studio.Session.Project.After!, baseline ), "Pinning changed the book" );

        // Close others from the unpinned tab keeps the pinned one.
        Choose( "book.xhtml", DocumentSurfacesText.CloseOtherTabs );
        Assert.True( Open().SequenceEqual( [ "second.xhtml", "book.xhtml" ] ), "Close others closed a pinned tab: " + string.Join( ",", Open() ) );

        // The pin belongs to the workspace: a layout switch and a reopened project keep it.
        Execute( studio, "layout-reset" );
        ReopenProject( studio, "pinned-tab.bookproof" );
        Assert.True( studio.State.IsPinned( BookSide.Revision, "second.xhtml" ) && Open()[ 0 ] == "second.xhtml" && Tab( "second.xhtml" ).Classes.Contains( "studio-pinned" ), "The pin did not survive a layout switch and reopening" );

        // The command releases the active tab's pin from the keyboard path.
        studio.ActivateBookSource( BookSide.Revision, "second.xhtml" );
        Execute( studio, "pin-document-tab" );
        Assert.True( !studio.State.IsPinned( BookSide.Revision, "second.xhtml" ) && !Tab( "second.xhtml" ).Classes.Contains( "studio-pinned" ), "The command did not release the pin" );
        Execute( studio, "pin-document-tab" );

        // A pin follows a renamed resource and goes with a closed one. #422 (#577) asked a renamed resource to drop its pin;
        // the owner decided on #584 (2026-12-08) that it keeps it, as renaming does not change the document.
        // GuiSuite.PinnedTabAcceptance.cs checks the removed resource, the draft prompt and the sides.
        studio.State.RenameResource( BookSide.Revision, "second.xhtml", "renamed.xhtml" );
        Assert.True( studio.State.IsPinned( BookSide.Revision, "renamed.xhtml" ) && !studio.State.IsPinned( BookSide.Revision, "second.xhtml" ), "The pin did not follow the renamed resource" );
        studio.State.RenameResource( BookSide.Revision, "renamed.xhtml", "second.xhtml" );
        studio.State.CloseOpenDocument( studio.Session.Project.After!, new( BookSide.Revision, "second.xhtml" ) );
        Assert.True( !studio.State.IsPinned( BookSide.Revision, "second.xhtml" ) && Open().SequenceEqual( [ "book.xhtml" ] ), "Closing a pinned document kept its pin" );
        studio.CloseTestSession();
        return;

        string[] Open() => [ .. studio.State.OpenDocumentPathsFor( BookSide.Revision, studio.Session.Project.After! ) ];

        TabItem Tab( string path ) => studio.DocumentTabs.Items.OfType<TabItem>().Single( item => item.Tag is DocumentLocation location && location.Path == path );

        MenuItem Menu( string path, params string[] headers )
        {
            var menu = Tab( path ).ContextMenu!;
            // Opening refreshes the menu's state; the item is read while the menu is closed again.
            menu.Open( Tab( path ) );
            Dispatcher.UIThread.RunJobs();
            menu.Close();
            Dispatcher.UIThread.RunJobs();
            return menu.Items.OfType<MenuItem>().Single( item => headers.Contains( item.Header as string ) );
        }

        void Choose( string path, params string[] headers )
        {
            Menu( path, headers ).RaiseEvent( new RoutedEventArgs( MenuItem.ClickEvent ) );
            Pump( studio.WhenIdleAsync() );
            Settle( studio );
        }
    }

    [ AvaloniaFact( DisplayName = "Show notes lists references with their notes across documents, filters and searches them, names problems and navigates without editing" ) ]
    public void NotesPanel()
    {
        var book = TwoChapterBook( "<p id='p1'>One<a id='r1' epub:type='noteref' href='#n1'>1</a> lost<a id='r2' epub:type='noteref' href='#gone'>2</a>.</p><aside id='n1' epub:type='footnote'><p>First note</p></aside>",
            "<p>Two<a id='r3' epub:type='noteref' href='#e1'>3</a>.</p><section><ol><li id='e1' epub:type='endnote'><p>Closing remark</p></li><li id='alone' epub:type='endnote'><p>Unused</p></li></ol></section>" );
        var studio = OpenRevision( book );
        var baseline = Snapshot( studio.Session.Project.After! );
        Execute( studio, "show-notes" );
        var list = Find<ListBox>( studio, "StudioNotesList" );
        var search = Find<TextBox>( studio, "StudioNotesSearch" );
        var filter = Find<ComboBox>( studio, "StudioNotesFilter" );
        var summary = Find<TextBlock>( studio, "StudioNotesSummary" );

        Assert.True( studio.ToolDock!.IsSelected( "notes" ) && list.IsEffectivelyVisible && search.IsKeyboardFocusWithin, "Show notes did not bring its panel forward with the search focused" );
        Assert.True( Listed().Select( note => ( note.Label, note.Problem ) ).SequenceEqual( [ ( "1", NoteProblem.None ), ( "2", NoteProblem.MissingNote ), ( "3", NoteProblem.None ), ( "", NoteProblem.Unreferenced ) ] ),
            "Listed notes: " + string.Join( "; ", Listed().Select( note => note.Label + ":" + note.Problem ) ) );
        Assert.True( summary.Text == UiText.Format( NavigationText.NotesSummary, 4, 4, 2 ), "Summary: " + summary.Text );
        Choose( 1 );
        Assert.True( Listed().Select( note => note.Label ).SequenceEqual( [ "1" ] ), "The footnote filter lists other notes" );
        Choose( 2 );
        Assert.True( Listed().Select( note => note.NoteId ).SequenceEqual( [ "e1", "alone" ] ), "The endnote filter lists other notes" );
        Choose( 3 );
        Assert.True( Listed().Select( note => note.Problem ).SequenceEqual( [ NoteProblem.MissingNote, NoteProblem.Unreferenced ] ) && list.Items.OfType<ListBoxItem>().All( item => item.Classes.Contains( "studio-note-problem" ) ),
            "The problem filter does not list exactly the broken and unreferenced notes" );
        Choose( 0 );
        Type( "closing" );
        Assert.True( Listed().Select( note => note.Label ).SequenceEqual( [ "3" ] ) && summary.Text == UiText.Format( NavigationText.NotesSummary, 1, 4, 2 ), "Search did not find the note by its text" );
        Type( "second.xhtml" );
        Assert.True( Listed().Length == 2, "Search did not find notes by their chapter" );
        Type( "" );

        var toReference = Find<Button>( studio, "StudioNoteGoToReference" );
        var toNote = Find<Button>( studio, "StudioNoteGoToBody" );
        Assert.True( !toReference.IsEnabled && !toNote.IsEnabled, "Note actions are offered without a selected note" );
        list.SelectedIndex = 1;
        Assert.True( toReference.IsEnabled && !toNote.IsEnabled, "A reference to a missing note offers its note" );
        list.SelectedIndex = 3;
        Assert.True( !toReference.IsEnabled && toNote.IsEnabled, "An unreferenced note offers a reference" );
        list.SelectedIndex = 2;
        Go( toReference );
        Assert.True( studio.State.ActivePath == "second.xhtml" && studio.State.ViewFor( BookSide.Revision, "second.xhtml" ).Position?.ElementId == "r3", "Go to reference did not open the reference: " + studio.GlobalStatus.Text );
        list.SelectedItem = list.Items.OfType<ListBoxItem>().Single( item => ( ( NoteEntry ) item.Tag! ).Label == "1" );
        Go( toNote );
        Assert.True( studio.State.ActivePath == "book.xhtml" && studio.State.ViewFor( BookSide.Revision, "book.xhtml" ).Position?.ElementId == "n1", "Go to note did not open the note" );
        Assert.True( Preserved( studio.Session.Project.After!, baseline ) && studio.Session.Buffers.All( buffer => !buffer.Modified ), "The notes panel edited the book" );

        // A draft is not guessed at: the list stays the committed one and says so.
        DraftBefore( studio, "One", " " );
        Pump( studio.RefreshLiveAsync() );
        Assert.True( summary.Text!.EndsWith( NavigationText.NotesDraftsNotListed, StringComparison.Ordinal ) && Listed().Length == 4, "An unapplied draft is not named: " + summary.Text );
        studio.CloseTestSession();
        return;

        NoteEntry[] Listed() => [ .. list.Items.OfType<ListBoxItem>().Select( item => ( NoteEntry ) item.Tag! ) ];

        void Choose( int index )
        {
            filter.SelectedIndex = index;
            Dispatcher.UIThread.RunJobs();
        }

        void Type( string text )
        {
            search.Text = text;
            Dispatcher.UIThread.RunJobs();
        }

        // Selecting enables the places the entry has; going there opens the document without a draft.
        void Go( Button action )
        {
            action.RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
            Dispatcher.UIThread.RunJobs();
            Pump( studio.RefreshLiveAsync() );
        }
    }

    // #381 and #677. The font step controls retain separate glyphs and the localized command title in their tips.
    [ AvaloniaFact( DisplayName = "Icon-only ribbon commands of one group have distinct glyphs, and command tips carry the shortcut and the state" ) ]
    public void RibbonIconsAndTips()
    {
        var studio = OpenBooks( NavigationBook(), NavigationBook() );
        Execute( studio, "two-way" );
        var repeated = new List<string>();
        foreach ( var ( tab, group ) in RibbonGroupsAt( studio, 1440 ) )
        {
            // An icon-only control shows one glyph and no text; a menu button adds its chevron and is told apart by it.
            var iconOnly = group.GetVisualDescendants().OfType<Button>()
                .Where( button => button.IsVisible && button.GetVisualDescendants().OfType<TextBlock>().All( text => !text.IsVisible || string.IsNullOrEmpty( text.Text ) ) );
            repeated.AddRange( SharedGlyphs( iconOnly ).Select( same => $"{tab}/{AutomationProperties.GetName( group )}: {same}" ) );
        }
        Assert.True( repeated.Count == 0, "Neighbouring icon-only commands share a glyph: " + string.Join( "; ", repeated ) );

        SelectRibbonPage( studio, StudioRibbonTab.Format );
        var bold = studio.Commands[ "bold" ].OfType<Button>().First( button => button.IsVisible );
        var shortcut = StudioCommandCatalog.Definitions.Single( definition => definition.Id == "bold" ).Shortcut!.ToString();
        Assert.True( AutomationProperties.GetName( bold ) == FormattingText.Bold && ToolTip.GetTip( bold ) as string == UiText.Format( ShellText.CommandWithShortcut, FormattingText.Bold, shortcut ),
            "Bold does not name its shortcut in its tip: " + ToolTip.GetTip( bold ) );
        var grow = studio.Commands[ "font-size-increase" ].OfType<Button>().First();
        Assert.True( ToolTip.GetTip( grow ) as string == FormattingText.RibbonIncreaseFontSize, "A command without a shortcut does not show its plain name" );

        SelectRibbonPage( studio, StudioRibbonTab.View );
        var blocks = studio.Commands[ "show-blocks" ].OfType<ToggleButton>().First();
        var on = studio.State.ShowBlockBoundaries;
        Assert.True( State().EndsWith( on ? ControlsText.CommandStateOn : ControlsText.CommandStateOff, StringComparison.Ordinal ) && State().StartsWith( RibbonText.RibbonBlockBoundaries, StringComparison.Ordinal ),
            "The toggle tip does not say its state: " + State() );
        Execute( studio, "show-blocks" );
        Assert.True( State().EndsWith( on ? ControlsText.CommandStateOff : ControlsText.CommandStateOn, StringComparison.Ordinal ), "The toggle tip kept the previous state: " + State() );
        studio.CloseTestSession();
        return;
        string State() => ( string ) ToolTip.GetTip( blocks )!;
    }

    [ AvaloniaFact( DisplayName = "Icon-only ribbon commands are equal squares of at least 24 DIP on at most two aligned rows in every tab and theme density" ) ]
    public void RibbonIconGrid()
    {
        var studio = OpenBooks( NavigationBook(), NavigationBook() );
        Execute( studio, "two-way" );
        const double tolerance = .5;
        var faults = new List<string>();
        foreach ( var width in new[] { 1440d, 1100d } )
        {
            foreach ( var ( tab, group ) in RibbonGroupsAt( studio, width ) )
            {
                var icons = group.GetVisualDescendants().OfType<Button>()
                    .Where( button => button.IsEffectivelyVisible && button.Classes.Contains( "studio-icon-command" ) && !button.Classes.Contains( "studio-gallery-page" ) )
                    .Select( button => ( Name: AutomationProperties.GetName( button ), Bounds: new Rect( button.TranslatePoint( default, group )!.Value, button.Bounds.Size ) ) )
                    .ToArray();
                if ( icons.Length == 0 )
                    continue;
                var where = $"{tab}/{AutomationProperties.GetName( group )} at {width}";
                faults.AddRange( icons.Where( icon => icon.Bounds.Width < 24 - tolerance || icon.Bounds.Height < 24 - tolerance || Math.Abs( icon.Bounds.Width - icon.Bounds.Height ) > 4 )
                    .Select( icon => $"{where}: {icon.Name} is {icon.Bounds.Width:0}x{icon.Bounds.Height:0}" ) );
                if ( icons.Select( icon => Math.Round( icon.Bounds.Width ) ).Distinct().Count() > 1 )
                {
                    faults.Add( $"{where}: icon widths differ ({string.Join( ",", icons.Select( icon => Math.Round( icon.Bounds.Width ) ).Distinct() )})" );
                }
                if ( icons.Select( icon => Math.Round( icon.Bounds.Y ) ).Distinct().Count() > 2 )
                {
                    faults.Add( $"{where}: icons stand on more than two rows ({string.Join( ",", icons.Select( icon => Math.Round( icon.Bounds.Y ) ).Distinct() )})" );
                }
            }
        }
        Assert.True( faults.Count == 0, string.Join( "; ", faults.Distinct().Take( 12 ) ) );
    }

    [ AvaloniaFact( DisplayName = "The divider between text panes switches uniform typography directly, keeps its mark, offers its settings and is absent beside the PDF" ) ]
    public void DividerUniformTypography()
    {
        var studio = OpenDemoDesign();
        Execute( studio, "two-way" );
        Settle( studio );
        var revision = Snapshot( studio.Session.Project.After! );

        Assert.True( Dividers().Length == 1 && Uniform( Dividers()[ 0 ] ) is { IsEffectivelyVisible: true } first && AutomationProperties.GetName( first ) == ReviewText.UniformTypography, "The text divider has no A=A switch" );
        var enabled = studio.State.UniformComparison.Enabled;
        Uniform( Dividers()[ 0 ] )!.RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
        PumpCommand( studio );
        Settle( studio );
        var uniform = Uniform( Dividers()[ 0 ] )!;
        Assert.True( studio.State.UniformComparison.Enabled == !enabled && uniform.Classes.Contains( "locked" ) == !enabled && ( ( string ) ToolTip.GetTip( uniform )! ).EndsWith( enabled ? ControlsText.CommandStateOff : ControlsText.CommandStateOn, StringComparison.Ordinal ),
            "A=A did not switch uniform typography and show its state: " + studio.GlobalStatus.Text );
        Assert.True( Preserved( studio.Session.Project.After!, revision ) && studio.Session.Buffers.All( buffer => !buffer.Modified ), "Uniform typography touched the book or made a draft" );

        var options = ( ( Panel ) Dividers()[ 0 ].Child! ).Children.OfType<Button>().Single( button => button.Classes.Contains( "studio-divider-sync-options" ) );
        Assert.True( ( ( MenuFlyout ) options.Flyout! ).Items.OfType<MenuItem>().Any( item => Equals( item.Header, DocumentSurfacesText.UniformTypographySettings ) ), "The divider's options lack the uniform typography settings" );
        var widths = Dividers().Select( divider => ( ( Grid ) divider.Parent! ).ColumnDefinitions[ Grid.GetColumn( divider ) ].ActualWidth ).ToArray();
        Assert.True( widths.All( width => width <= StudioLayout.Number( "Shell.Divider", studio ) + .5 ), "The control widened the splitter" );

        // With a scan the divider beside the PDF synchronizes only; the one between the text panes keeps A=A.
        Execute( studio, "three-way" );
        Settle( studio );
        var dividers = Dividers();
        Assert.True( dividers.Length == 2 && Uniform( dividers[ 0 ] ) is null && Uniform( dividers[ 1 ] ) is not null, "A=A is offered beside the PDF or missing between the text panes" );
        studio.CloseTestSession();
        return;

        Border[] Dividers() => [ .. studio.EditorHost.GetVisualDescendants().OfType<Border>().Where( border => border.Classes.Contains( "studio-divider-sync" ) ).OrderBy( border => border.TranslatePoint( default, studio )!.Value.X ) ];

        Button? Uniform( Border divider ) => ( ( Panel ) divider.Child! ).Children.OfType<Button>().SingleOrDefault( button => button.Classes.Contains( "studio-divider-uniform" ) );
    }
}
