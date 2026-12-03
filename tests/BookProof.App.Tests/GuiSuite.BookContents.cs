using Avalonia.LogicalTree;
using Avalonia.Automation;
using Avalonia.Controls.Primitives;

internal sealed partial class GuiSuite
{
    private void BookContentsPanel() => Test( "The book panel separates reading contents from resources, marks only the active document and navigates without touching drafts",
        () =>
    {
        var book = TwoChapterBook( "<h1>Same</h1><p>hello</p><h2 id='deep'>Deep</h2>", "<h1>Same</h1><p>Two</p>" );
        var studio = OpenRevision( book );
        var list = Find<ListBox>( studio, "StudioContentsList" );
        var tree = Find<TreeView>( studio, "StudioBookTree" );
        var contentsView = Find<ToggleButton>( studio, "StudioBookContentsView" );
        var resourcesView = Find<ToggleButton>( studio, "StudioBookResourcesView" );
        ContentsTarget[] Targets() => [ .. list.Items.OfType<ListBoxItem>().Select( item => ( ContentsTarget ) item.Tag! ) ];
        string? MarkedPath() => ( ( list.SelectedItem as ListBoxItem )?.Tag as ContentsTarget )?.Location.Path;

        var expected = BookContents.Read( studio.Session.Project.After! );
        Check( expected.Length > 1 && Targets().Select( target => ( target.Label, target.Location.Path, target.Location.ElementId ) ).SequenceEqual( expected.Select( entry => ( entry.Label, entry.Path, entry.ElementId ) ) ),
            "The panel does not list the book's reading contents: " + string.Join( "; ", Targets().Select( target => target.Label ) ) );
        var documents = studio.Session.Project.After!.Documents.Select( document => document.Path ).ToHashSet();
        Check( Targets().All( target => target.Location.Side == BookSide.Revision && documents.Contains( target.Location.Path ) ), "A package resource poses as contents" );
        Check( contentsView.IsChecked == true && list.IsEffectivelyVisible && !tree.IsEffectivelyVisible && AutomationProperties.GetName( list ) == UiText.Contents,
            "The contents are not the panel's first view" );
        Check( MarkedPath() == studio.State.ActivePath, $"The marked entry {MarkedPath()} is not the active document {studio.State.ActivePath}" );

        // A draft in the first chapter survives going to the second one through the contents.
        var code = PlaceCodeCaret( studio, BookSide.Revision, "book.xhtml", "hello", 0 );
        code.Document.Insert( code.CaretOffset, "x" );
        Dispatcher.UIThread.RunJobs();
        var draft = studio.Session.Open( BookSide.Revision, "book.xhtml" ).Draft;
        var second = list.Items.OfType<ListBoxItem>().First( item => ( ( ContentsTarget ) item.Tag! ).Location.Path == "second.xhtml" );
        list.SelectedItem = second;
        Dispatcher.UIThread.RunJobs();
        Pump( studio.RefreshLiveAsync() );
        Check( studio.State.ActivePath == "second.xhtml" && MarkedPath() == "second.xhtml", "The contents did not open the chosen chapter: " + studio.State.ActivePath + " · " + studio.GlobalStatus.Text );
        Check( studio.Session.Open( BookSide.Revision, "book.xhtml" ).Draft == draft && studio.Session.Open( BookSide.Revision, "book.xhtml" ).Modified, "Navigating by contents lost a draft" );
        Check( Targets().Count( target => target.Location.Path == MarkedPath() && ReferenceEquals( list.SelectedItem, list.Items.OfType<ListBoxItem>().First( item => ReferenceEquals( item.Tag, target ) ) ) ) == 1,
            "More than one entry stands for the active document" );

        // The resources are the other view; its command shows it and the contents command returns.
        Execute( studio, "focus-book" );
        Check( resourcesView.IsChecked == true && contentsView.IsChecked == false && tree.IsEffectivelyVisible && !list.IsEffectivelyVisible, "The resources command did not show the resources" );
        Check( ( tree.SelectedItem as TreeViewItem )?.Tag is DocumentLocation { Path: "second.xhtml", Side: BookSide.Revision }, "The resources select something other than the focused document" );
        Execute( studio, "book-contents" );
        Check( contentsView.IsChecked == true && list.IsEffectivelyVisible && !tree.IsEffectivelyVisible, "The contents command did not return to the contents" );
        studio.CloseTestSession();
    } );

    private void BookContentsKeyboardAndCompare() => Test( "Reading contents move by keyboard and list the book of the active source in a comparison",
        () =>
    {
        var ( studio, booksPreserved ) = OpenTwoNavigationBooks();
        var list = Find<ListBox>( studio, "StudioContentsList" );
        var caption = list.GetVisualAncestors().OfType<Grid>().First().Children.OfType<TextBlock>().Single();
        ContentsTarget? Marked() => ( list.SelectedItem as ListBoxItem )?.Tag as ContentsTarget;
        BookSide[] Sides() => [ .. list.Items.OfType<ListBoxItem>().Select( item => ( ( ContentsTarget ) item.Tag! ).Location.Side ).Distinct() ];

        Execute( studio, "book-contents" );
        Check( list.IsKeyboardFocusWithin, "The contents command did not focus the contents" );
        var first = Marked();
        Check( first is not null && Sides().SequenceEqual( [ BookSide.Revision ] ), "The editing workspace does not list the revision's contents" );
        KeyStroke( studio, Key.Down, RawInputModifiers.None, PhysicalKey.ArrowDown, null );
        Dispatcher.UIThread.RunJobs();
        Pump( studio.RefreshLiveAsync() );
        var next = Marked();
        Check( next is not null && !Equals( next.Location, first!.Location ) && studio.State.ActivePath == next.Location.Path,
            $"Down did not open the next entry: {next?.Label} · {studio.State.ActivePath}" );

        // A comparison lists the contents of the source being read, named by its file.
        Execute( studio, "two-way" );
        Settle( studio );
        var original = studio.Session.Project.Before!;
        studio.ActivateBookSource( BookSide.Original, original.Documents[ 0 ].Path );
        Pump( studio.RefreshLiveAsync() );
        Check( Sides().SequenceEqual( [ BookSide.Original ] ) && caption.Text == original.Name.ToUpper( System.Globalization.CultureInfo.CurrentUICulture ) && Marked()?.Location.Path == studio.State.ActivePath,
            $"The comparison does not list the active source: {caption.Text} · {string.Join( ",", Sides() )}" );
        Check( booksPreserved(), "Reading contents changed a book" );
        studio.CloseTestSession();
    } );

    private void HomeQuickStyleGallery() => Test( "The Home quick gallery previews a style without editing, rolls the preview back and applies the chosen style like the Styles gallery",
        () =>
    {
        var studio = OpenRevision( Sample( "revision.epub" ) );
        studio.SelectParagraph( studio.Session.Open( BookSide.Revision, "book.xhtml" ), 1 );
        var ( home, expanded, panel ) = ExpandHomeStyleGallery( studio );
        var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
        expanded.Hide();
        Dispatcher.UIThread.RunJobs();
        var quick = ( Control ) Find<ContentControl>( studio, "StudioQuickStyleGallery" ).Content!;
        var cards = quick.GetLogicalDescendants().OfType<Button>().Where( card => card.Classes.Contains( "studio-style-card" ) ).ToArray();
        var viewport = cards[ 0 ].FindAncestorOfType<ScrollViewer>()!;
        Check( home.GetVisualDescendants().Contains( viewport ) && viewport.Bounds.Width == StudioLayout.Number( "StyleGallery.Quick.Width", studio ), "Home does not show the quick gallery at its whole-card width" );

        // Focusing a card of the expanded gallery previews it on the selected paragraph; closing without a choice restores it.
        SelectableTextBlock Paragraph() => studio.EditorHost.GetVisualDescendants().OfType<SelectableTextBlock>().ElementAt( 1 );
        var size = Paragraph().FontSize;
        var draft = buffer.Draft;
        ( _, expanded, panel ) = ExpandHomeStyleGallery( studio );
        var heading = panel.GetLogicalDescendants().OfType<Button>().Single( card => card.Tag as string == "select-style:heading-2" );
        Check( heading.Focus(), "A gallery card cannot take the focus" );
        Dispatcher.UIThread.RunJobs();
        Check( Paragraph().FontSize > size && buffer.Draft == draft && !buffer.Modified, "The preview did not show on the paragraph or it edited the document" );
        expanded.Hide();
        Dispatcher.UIThread.RunJobs();
        Check( Paragraph().FontSize == size && buffer.Draft == draft, "Closing the gallery without a choice left the preview" );

        // The quick card applies the same command as the Styles gallery card.
        cards.Single( card => studio.Commands[ "select-style:heading-2" ].Contains( card ) ).RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
        Pump( studio.CommandTask );
        Check( studio.Session.Open( BookSide.Revision, "book.xhtml" ).Draft.Contains( "bp-heading-2", StringComparison.Ordinal ), "The quick gallery did not apply the style: " + studio.GlobalStatus.Text );
        SelectRibbonPage( studio, StudioRibbonTab.Styles );
        Check( StyleGalleryCard( studio, "heading-2" ).Classes.Contains( "selected" ), "The Styles gallery does not show the style applied from Home" );
        studio.CloseTestSession();
    } );
}
