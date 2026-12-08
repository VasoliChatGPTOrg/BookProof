namespace Vipl.BookProof.App.Tests;

internal sealed partial class GuiSuite
{
    // Issue #604 (behavioral coverage for commands that no test named): the document tab commands of the shared registry, which
    // other tests reached only through their shortcuts. Previous and next select the adjacent tab and wrap around, move left and
    // right reorder the active tab, close closes it, and with one tab left switching says why; the book and drafts never change.
    // Issue #619: previous and next also switch in Design with the current-HTML scope, where the selected tab could still name
    // the earlier document and previous counted from it.
    private void DocumentTabCommands() => Test( "Document tab commands select adjacent tabs with wrap-around, reorder and close the active tab and explain why one tab cannot switch",
        () =>
    {
        var studio = OpenRevision( NavigationBook() );
        RunAndSettle( "view-code", "next-document-tab" );
        var revision = Snapshot( studio.Session.Project.After! );
        Check( Tabs().SequenceEqual( [ "book.xhtml", "second.xhtml" ] ) && studio.State.ActivePath == "second.xhtml",
            $"Next tab did not open the second of two tabs: {string.Join( ", ", Tabs() )}, active {studio.State.ActivePath}" );

        RunAndSettle( "previous-document-tab" );
        Check( studio.State.ActivePath == "book.xhtml", "Previous tab did not select the first document: " + studio.State.ActivePath );
        RunAndSettle( "previous-document-tab" );
        Check( studio.State.ActivePath == "second.xhtml", "Previous tab did not wrap around to the last document" );
        RunAndSettle( "next-document-tab" );
        Check( studio.State.ActivePath == "book.xhtml", "Next tab did not wrap around to the first document" );

        RunAndSettle( "next-document-tab", "move-tab-left" );
        Check( Tabs().SequenceEqual( [ "second.xhtml", "book.xhtml" ] ) && studio.State.ActivePath == "second.xhtml", "Move left did not move the active tab: " + string.Join( ", ", Tabs() ) );
        RunAndSettle( "move-tab-right" );
        Check( Tabs().SequenceEqual( [ "book.xhtml", "second.xhtml" ] ), "Move right did not move the tab back: " + string.Join( ", ", Tabs() ) );

        RunAndSettle( "close-document" );
        Check( Tabs().SequenceEqual( [ "book.xhtml" ] ) && studio.State.ActivePath == "book.xhtml", "Close did not close the active tab: " + string.Join( ", ", Tabs() ) );
        Check( studio.CommandUnavailable( "next-document-tab" ) == UiText.OpenAnotherDocumentToSwitchTabs, "One tab does not say why it cannot switch" );
        Check( BookUntouched( studio, revision ), "A tab command changed the book or left a draft" );
        studio.CloseTestSession();

        // Issue #619: in Design with the current-HTML scope previous and next switch documents as they do in Code.
        var design = OpenTwoDocumentTabs();
        Execute( design, "previous-document-tab" );
        Settle( design );
        Check( design.State is { ActivePath: "book.xhtml", Editor: EditorView.Design }, "Previous tab did not switch in Design: " + design.State.ActivePath );
        Execute( design, "previous-document-tab" );
        Settle( design );
        Check( design.State.ActivePath == "second.xhtml", "Previous tab did not wrap around in Design: " + design.State.ActivePath );
        design.CloseTestSession();
        return;

        string[] Tabs() => [ .. studio.DocumentTabs.Items.OfType<TabItem>().Select( tab => ( ( DocumentLocation ) tab.Tag! ).Path ) ];

        void RunAndSettle( params string[] commands )
        {
            Execute( studio, commands );
            Settle( studio );
        }
    } );
}
