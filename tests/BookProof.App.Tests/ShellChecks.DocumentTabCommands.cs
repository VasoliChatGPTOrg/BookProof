

namespace Vipl.BookProof.App.Tests;

public sealed partial class ShellChecks
{
    // #709. File navigation belongs to one book. Switching tools or closing a chapter must preserve that book and its other drafts.
    [ AvaloniaFact( DisplayName = "Edit, Structure and Styles keep a book beside its local files and close only the selected chapter" ) ]
    public void BookOwnsLocalFiles()
    {
        var studio = OpenTwoDocumentTabs();
        var book = Assert.IsType<TabItem>( studio.BookTabs.SelectedItem );
        Assert.Equal( BookSide.Revision, Assert.IsType<BookSide>( book.Tag ) );
        var draft = AppendToDraft( studio, "book.xhtml", "<!-- inactive draft -->" );
        foreach ( var workspace in new[] { "workspace-structure", "workspace-styles", "workspace-edit" } )
        {
            Execute( studio, workspace );
            Settle( studio );
            Assert.Same( book, studio.BookTabs.SelectedItem );
            Assert.Contains( StudioClasses.Draft, book.Classes );
            Assert.True( studio.BookTabs.IsEffectivelyVisible && studio.DocumentTabs.IsEffectivelyVisible );
            // #709. The 2811 desktop control tree had 32 DIP tabs inside a 34 DIP row.
            Assert.Equal( 32d, studio.BookTabs.Bounds.Height );
            Assert.Equal( studio.BookTabs.Bounds.Height, studio.DocumentTabs.Bounds.Height );
            Assert.True( book.Bounds.Height <= studio.BookTabs.Bounds.Height );
            Assert.Equal( studio.BookTabs.Bounds.Y, studio.DocumentTabs.Bounds.Y );
            Assert.True( studio.BookTabs.Bounds.Right <= studio.DocumentTabs.Bounds.Left );
            Assert.Equal( 2, studio.DocumentTabs.ItemCount );
            Assert.True( studio.DocumentTabs.SelectedItem is TabItem { Tag: DocumentLocation { Path: "second.xhtml" } } );
        }

        PressCloseTab( studio );
        Assert.Same( book, studio.BookTabs.SelectedItem );
        Assert.Equal( "book.xhtml", studio.State.ActivePath );
        Assert.Single( studio.DocumentTabs.Items.OfType<TabItem>() );
        Assert.True( draft.Modified );
    }

    private static void PressCloseTab( StudioWindow studio )
    {
        studio.KeyPress( Key.W, CommandKey, PhysicalKey.W, "w" );
        studio.KeyRelease( Key.W, CommandKey, PhysicalKey.W, "w" );
        Pump( studio.WhenIdleAsync() );
    }

    // #577, #584 and #646. Pinned tabs lead in pin order. A refused move must never report a new position.
    [ AvaloniaFact( DisplayName = "Pinned tabs keep their order and never report a move across the pin boundary" ) ]
    public void PinnedTabMovement()
    {
        var studio = OpenTwoDocumentTabs();
        const BookSide side = BookSide.Revision;
        var revision = Snapshot( studio.Session.Project.After! );
        Execute( studio, "pin-document-tab" );
        var status = studio.GlobalStatus.Text;
        Assert.True( studio.State.IsPinned( side, "second.xhtml" ) );
        Pump( studio.MoveDocumentTabAsync( new( side, "second.xhtml" ), 1 ) );
        Assert.True( studio.State.OpenDocuments[ side ] is [ "second.xhtml", "book.xhtml" ] );
        Assert.True( studio.GlobalStatus.Text == status );
        Assert.True( studio.CommandUnavailable( "move-tab-right" ) is not null );
        Execute( studio, "next-document-tab" );
        Settle( studio );
        Assert.Equal( "book.xhtml", studio.State.ActivePath );
        Assert.True( studio.CommandUnavailable( "move-tab-left" ) is not null );
        Pump( studio.ReorderDocumentTabAsync( new( side, "book.xhtml" ), 0 ) );
        Assert.True( studio.State.OpenDocuments[ side ] is [ "second.xhtml", "book.xhtml" ] );
        Assert.True( BookUntouched( studio, revision ) );
    }

    // Issue #604 (behavioral coverage for commands that no test named): the document tab commands of the shared registry, which
    // other tests reached only through their shortcuts. Previous and next select the adjacent tab and wrap around, move left and
    // right reorder the active tab, close closes it, and with one tab left switching says why; the book and drafts never change.
    // Issue #619: previous and next also switch in Design with the current-HTML scope, where the selected tab could still name
    // the earlier document and previous counted from it.
    [ AvaloniaFact( DisplayName = "Document tab commands select adjacent tabs with wrap-around, reorder and close the active tab and explain why one tab cannot switch" ) ]
    public void DocumentTabCommands()
    {
        var studio = OpenRevision( NavigationBook() );
        RunAndSettle( "view-code", "next-document-tab" );
        var revision = Snapshot( studio.Session.Project.After! );
        Assert.True( Tabs().SequenceEqual( [ "book.xhtml", "second.xhtml" ] ) && studio.State.ActivePath == "second.xhtml",
            $"Next tab did not open the second of two tabs: {string.Join( ", ", Tabs() )}, active {studio.State.ActivePath}" );

        RunAndSettle( "previous-document-tab" );
        Assert.True( studio.State.ActivePath == "book.xhtml", "Previous tab did not select the first document: " + studio.State.ActivePath );
        RunAndSettle( "previous-document-tab" );
        Assert.True( studio.State.ActivePath == "second.xhtml", "Previous tab did not wrap around to the last document" );
        RunAndSettle( "next-document-tab" );
        Assert.True( studio.State.ActivePath == "book.xhtml", "Next tab did not wrap around to the first document" );

        RunAndSettle( "next-document-tab", "move-tab-left" );
        Assert.True( Tabs().SequenceEqual( [ "second.xhtml", "book.xhtml" ] ) && studio.State.ActivePath == "second.xhtml", "Move left did not move the active tab: " + string.Join( ", ", Tabs() ) );
        RunAndSettle( "move-tab-right" );
        Assert.True( Tabs().SequenceEqual( [ "book.xhtml", "second.xhtml" ] ), "Move right did not move the tab back: " + string.Join( ", ", Tabs() ) );

        RunAndSettle( "close-document" );
        Assert.True( Tabs().SequenceEqual( [ "book.xhtml" ] ) && studio.State.ActivePath == "book.xhtml", "Close did not close the active tab: " + string.Join( ", ", Tabs() ) );
        Assert.True( studio.CommandUnavailable( "next-document-tab" ) == DocumentSurfacesText.OpenAnotherDocumentToSwitchTabs, "One tab does not say why it cannot switch" );
        Assert.True( BookUntouched( studio, revision ), "A tab command changed the book or left a draft" );
        studio.CloseTestSession();

        // Issue #619: in Design with the current-HTML scope previous and next switch documents as they do in Code.
        var design = OpenTwoDocumentTabs();
        Execute( design, "previous-document-tab" );
        Settle( design );
        Assert.True( design.State is { ActivePath: "book.xhtml", Editor: EditorView.Design }, "Previous tab did not switch in Design: " + design.State.ActivePath );
        Execute( design, "previous-document-tab" );
        Settle( design );
        Assert.True( design.State.ActivePath == "second.xhtml", "Previous tab did not wrap around in Design: " + design.State.ActivePath );
        design.CloseTestSession();
        return;

        string[] Tabs() => [ .. studio.DocumentTabs.Items.OfType<TabItem>().Select( tab => ( ( DocumentLocation ) tab.Tag! ).Path ) ];

        void RunAndSettle( params string[] commands )
        {
            Execute( studio, commands );
            Settle( studio );
        }
    }
}
