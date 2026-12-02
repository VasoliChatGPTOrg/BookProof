using System.Xml.Linq;
using BookProof.App.Dialogs.Publication;

internal sealed partial class GuiSuite
{
    private const string XhtmlOpen = "<html xmlns='http://www.w3.org/1999/xhtml' xmlns:epub='http://www.idpf.org/2007/ops'><head><title>Generated</title></head><body>";

    /// <summary>Runs a generating command, checks its preview and confirms or cancels it.</summary>
    private string[] PreviewGeneratedList( StudioWindow studio, string command, bool insert )
    {
        var ( dialog, operation ) = OpenTextDialog<GeneratedListDialog>( studio, command );
        var lines = dialog.GetVisualDescendants().OfType<ListBox>().Single().Items.OfType<string>().ToArray();
        InvokeTextDialogButton( dialog, insert ? UiText.Insert : UiText.Cancel, operation );
        return lines;
    }

    /// <summary>The navigation book with both of its chapters replaced by the given body markup.</summary>
    private Book TwoChapterBook( string firstBody, string secondBody )
    {
        var book = NavigationBook();
        Pump( book.ReplaceDocumentSourceAsync( "book.xhtml", XhtmlOpen + firstBody + "</body></html>" ) );
        Pump( book.ReplaceDocumentSourceAsync( "second.xhtml", XhtmlOpen + secondBody + "</body></html>" ) );
        return book;
    }

    /// <summary>The resource a pane header names; in Compare the label starts with the book's file name.</summary>
    private static string ShownResource( TextBlock file ) => file.Text!.Split( " · " )[ ^ 1 ];

    private static Border SourceHeader( StudioWindow studio, BookSide side ) =>
        studio.EditorHost.GetVisualDescendants().OfType<Border>().Single( item => item.Name == $"Studio{side}SourceHeader" );

    private void GeneratedLists()
    {
        Test( "List of figures lists captioned figures of every chapter in reading order, links only unique targets, regenerates in place and undoes",
            () =>
        {
            var book = TwoChapterBook( "<p id='start'>Text</p><figure id='f1'><img src='a.png' alt=''/><figcaption>Figure 1. First &amp; foremost</figcaption></figure>"
                + "<figure><img src='b.png' alt=''/><figcaption>No   identifier</figcaption></figure><figure id='plain'><img src='c.png' alt=''/></figure>",
                "<figure id='f2'><figcaption>Figure 2. Second chapter</figcaption></figure>"
                + "<figure id='dup'><figcaption>Twin A</figcaption></figure><p id='dup'>clash</p>" );
            var studio = OpenRevision( book );
            var code = PlaceCodeCaret( studio, BookSide.Revision, "book.xhtml", "Text", 0 );
            var source = code.Text;

            Check( PreviewGeneratedList( studio, "list-of-figures", insert: false ).Length == 4 && code.Text == source && !studio.Session.Open( BookSide.Revision, "book.xhtml" ).Modified,
                "Cancelling the preview changed the document" );

            var lines = PreviewGeneratedList( studio, "list-of-figures", insert: true );
            Check( lines.Length == 4 && lines[ 0 ].Contains( "Figure 1. First & foremost", StringComparison.Ordinal ) && lines[ 3 ].Contains( "Twin A", StringComparison.Ordinal ),
                "The preview is not in reading order: " + string.Join( " | ", lines ) );
            Check( code.Text.Contains( FigureList.SectionId, StringComparison.Ordinal ), "The list was not written: " + studio.GlobalStatus.Text );
            var section = XDocument.Parse( code.Text ).Descendants().Single( element => ( string? ) element.Attribute( "id" ) == FigureList.SectionId );
            var items = section.Descendants().Where( element => element.Name.LocalName == "li" ).ToArray();
            string? Href( XElement item ) => ( string? ) item.Elements().SingleOrDefault()?.Attribute( "href" );
            Check( items.Length == 4 && Href( items[ 0 ] ) == "#f1" && Href( items[ 1 ] ) is null && items[ 1 ].Value == "No identifier" && Href( items[ 2 ] ) == "second.xhtml#f2" && Href( items[ 3 ] ) is null,
                "The generated list does not link exactly the unique targets: " + section );
            Check( section.ElementsBeforeSelf().Last().Attribute( "id" )?.Value == "start", "The list was not inserted after the caret's block" );

            Execute( studio, "undo" );
            var revision = studio.Session.Open( BookSide.Revision, "book.xhtml" );
            Check( studio.Session.Project.After!.GetDocumentSource( "book.xhtml" ) == source && revision.Draft == source, "Undo did not restore the document exactly: " + studio.GlobalStatus.Text );

            // Generating twice keeps one list: the second run replaces the marked section instead of adding another.
            foreach ( var _ in new[] { 1, 2 } )
            {
                PlaceCodeCaret( studio, BookSide.Revision, "book.xhtml", "Text", 0 );
                PreviewGeneratedList( studio, "list-of-figures", insert: true );
            }
            // A committed transaction rebuilds the pane, so the book's own source is read instead of the earlier editor.
            Check( XDocument.Parse( studio.Session.Project.After!.GetDocumentSource( "book.xhtml" ) ).Descendants().Count( element => ( string? ) element.Attribute( "id" ) == FigureList.SectionId ) == 1,
                "Generating again added a second list: " + studio.GlobalStatus.Text );
            studio.CloseTestSession();
        } );

        Test( "Insert index rebuilds the entry list from marked terms, drops locators without an occurrence, sorts for the book and undoes in one step",
            () =>
        {
            var book = TwoChapterBook( "<p>A <span id='bookproof-index-1' epub:type='index-term'>zebra</span> and an <span id='bookproof-index-2' epub:type='index-term'>Apple</span>"
                + " and a second <span id='bookproof-index-3' epub:type='index-term'>zebra</span>.</p>",
                "<p id='tail'>Tail</p><section epub:type='index'><ul epub:type='index-entry-list'>"
                + "<li epub:type='index-entry'><span epub:type='index-term'>zebra</span> <a epub:type='index-locator' href='book.xhtml#bookproof-index-1'>1</a>, <a epub:type='index-locator' href='book.xhtml#gone'>2</a></li>"
                + "<li epub:type='index-entry'>See also: mammals</li></ul></section>" );
            var studio = OpenRevision( book );
            var baseline = Snapshot( studio.Session.Project.After! );
            PlaceCodeCaret( studio, BookSide.Revision, "book.xhtml", "second", 0 );

            var lines = PreviewGeneratedList( studio, "insert-index", insert: true );
            Check( lines.Length == 3 && lines[ 0 ].StartsWith( "Apple", StringComparison.Ordinal ), "The preview is not sorted: " + string.Join( " | ", lines ) );
            var index = XDocument.Parse( studio.Session.Project.After!.GetDocumentSource( "second.xhtml" ) ).Descendants().Single( element => element.Name.LocalName == "ul" );
            var entries = index.Elements().ToArray();
            string[] Targets( XElement entry ) => [ .. entry.Elements().Where( element => element.Name.LocalName == "a" ).Select( element => ( string ) element.Attribute( "href" )! ) ];
            Check( entries.Length == 3 && entries[ 0 ].Elements().First().Value == "Apple" && Targets( entries[ 0 ] ).SequenceEqual( [ "book.xhtml#bookproof-index-2" ] ),
                "Apple did not get its own entry first: " + index );
            Check( entries[ 1 ].Value == "See also: mammals", "The hand-written entry was changed or moved out of order: " + index );
            Check( Targets( entries[ 2 ] ).SequenceEqual( [ "book.xhtml#bookproof-index-1", "book.xhtml#bookproof-index-3" ] ) && entries[ 2 ].Elements().Where( element => element.Name.LocalName == "a" ).Select( element => element.Value ).SequenceEqual( [ "1", "2" ] ),
                "The zebra entry kept a dead locator or missed an occurrence: " + index );
            UndoRestores( studio, () => Preserved( studio.Session.Project.After!, baseline ), "Undo did not restore both documents" );
            studio.CloseTestSession();
        } );

        Test( "Compare names each pane by its role, swapping changes only their order and the status bar repeats no editor mode",
            () =>
        {
            var ( studio, booksPreserved ) = OpenTwoNavigationBooks();
            Execute( studio, "two-way" );
            Border Header( BookSide side ) => SourceHeader( studio, side );
            string Title( BookSide side ) => Header( side ).GetVisualDescendants().OfType<TextBlock>().First().Text!;
            string File( BookSide side ) => studio.EditorHost.GetVisualDescendants().OfType<TextBlock>().Single( item => item.Name == $"Studio{side}SourceFile" ).Text!;
            double Left( BookSide side ) => Header( side ).TranslatePoint( default, studio )!.Value.X;

            Check( Title( BookSide.Revision ) == UiText.CurrentEpubSourceHeader && Title( BookSide.Original ) == UiText.OriginalEpubSourceHeader,
                $"Pane titles: {Title( BookSide.Original )} / {Title( BookSide.Revision )}" );
            Check( File( BookSide.Revision ).Contains( studio.Session.Project.After!.Name, StringComparison.Ordinal ) && File( BookSide.Revision ).Contains( "book.xhtml", StringComparison.Ordinal ),
                "The pane does not name its file and resource: " + File( BookSide.Revision ) );
            Check( Left( BookSide.Original ) < Left( BookSide.Revision ), "The original does not start on the left" );

            Execute( studio, "swap-text-panes" );
            Check( Left( BookSide.Revision ) < Left( BookSide.Original ) && Title( BookSide.Revision ) == UiText.CurrentEpubSourceHeader && Header( BookSide.Original ).Classes.Contains( "studio-read-only" ),
                "Swapping changed a role instead of only the order" );
            Execute( studio, "swap-text-panes" );
            Check( Left( BookSide.Original ) < Left( BookSide.Revision ) && booksPreserved(), "Swapping twice did not restore the order or changed a book" );

            Check( !studio.Commands[ "view-code" ].OfType<Button>().Any( button => button.Classes.Contains( "studio-editor-mode" ) ), "The status bar still repeats the editor modes" );
            studio.CloseTestSession();
        } );

        Test( "A document tab offers Close others, Maximize editor and Reveal in Resources and names the tracked issue of Pin, Split and Float",
            () =>
        {
            var studio = OpenNavigationRevision();
            studio.ActivateBookSource( BookSide.Revision, "book.xhtml" );
            Execute( studio, "current-html" );
            studio.ActivateBookSource( BookSide.Revision, "second.xhtml" );
            Settle( studio );
            var tab = studio.DocumentTabs.Items.OfType<TabItem>().Single( item => item.Tag is DocumentLocation { Path: "second.xhtml" } );
            var headers = tab.ContextMenu!.Items.OfType<MenuItem>().Select( item => item.Header as string ).ToArray();
            string[] expected = [ UiText.CloseOtherTabs, UiText.PinTab, UiText.SplitRight, UiText.SplitDown, UiText.FloatDocument, UiText.MaximizeEditor, UiText.RevealInResources ];
            Check( expected.All( headers.Contains ), "The tab menu lacks: " + string.Join( ", ", expected.Except( headers ) ) );

            ExpectTrackedNotice( studio, "pin-document-tab", UiText.PinTab, 422 );

            var open = studio.State.OpenDocumentPathsFor( BookSide.Revision, studio.Session.Project.After! ).ToArray();
            Check( open.Length == 2, "The fixture does not have two open tabs: " + string.Join( ",", open ) );
            tab.ContextMenu.Items.OfType<MenuItem>().Single( item => Equals( item.Header, UiText.CloseOtherTabs ) ).RaiseEvent( new RoutedEventArgs( MenuItem.ClickEvent ) );
            Pump( studio.DocumentTabActionTask );
            Settle( studio );
            Check( studio.State.OpenDocumentPathsFor( BookSide.Revision, studio.Session.Project.After! ).SequenceEqual( [ "second.xhtml" ] ), "Close others did not leave exactly the chosen tab" );
            studio.CloseTestSession();
        } );
    }
}
