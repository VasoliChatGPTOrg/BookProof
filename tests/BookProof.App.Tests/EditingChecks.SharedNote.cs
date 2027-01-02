using System.Xml.Linq;

namespace Vipl.BookProof.App.Tests;

public sealed partial class EditingChecks
{
    // #753. Two calls in one chapter share a body in another. Reopening the chapter must not split their undo history.
    [ Trait( "Category", "WindowsAcceptance" ) ]
    [ AvaloniaFact( DisplayName = "Removing one edited note reference preserves navigation to the other and Undo restores both documents after reopening the tab" ) ]
    public void SharedNoteAfterReopening()
    {
        const string chapter = "<p>Lead <a id='r1' epub:type='noteref' href='second.xhtml#n'>First</a> and <a id='r2' epub:type='noteref' href='second.xhtml#n'>Second</a>.</p>";
        const string notes = "<aside id='n' epub:type='footnote'><p>Original note</p><a epub:type='backlink' href='book.xhtml#r1'>back</a><a epub:type='backlink' href='book.xhtml#r2'>back</a></aside>";
        var studio = OpenBooks( TwoChapterBook( chapter, notes ), TwoChapterBook( chapter, notes ), "edit" );
        var original = Snapshot( studio.Session.Project.Before! );
        EditReference( "First", "[1]" );
        EditReference( "Second", "[2]" );
        var edited = Snapshot( studio.Session.Project.After! );
        var calls = Read( "book.xhtml" );
        Assert.Equal( "[1]", GuiListElement( calls, "r1" ).Value );
        Assert.Equal( "[2]", GuiListElement( calls, "r2" ).Value );

        PlaceCodeCaret( studio, BookSide.Revision, "book.xhtml", "[1]", 1 );
        var ( dialog, removal ) = OpenViewDialog<ConfirmationDialog>( studio, "footnote-remove" );
        Assert.Equal( "StudioRemoveFootnoteDialog", dialog.Name );
        InvokeTextDialogButton( dialog, RichContentText.RibbonRemoveFootnote, removal );
        Settle( studio );
        var remaining = Assert.Single( Read( "book.xhtml" ).Descendants(), element => element.Name.LocalName == "a" );
        Assert.Equal( "r2", remaining.Attribute( "id" )?.Value );
        Assert.Equal( "second.xhtml#n", remaining.Attribute( "href" )?.Value );
        var body = GuiListElement( Read( "second.xhtml" ), "n" );
        Assert.Contains( "Shared note", body.Value, StringComparison.Ordinal );
        Assert.Equal( "book.xhtml#r2", Assert.Single( body.Descendants().Attributes( "href" ) ).Value );

        PlaceCodeCaret( studio, BookSide.Revision, "book.xhtml", "Lead", 1 );
        Execute( studio, "next-note" );
        Assert.Equal( "r2", studio.State.ViewFor( BookSide.Revision, "book.xhtml" ).Position?.ElementId );
        PlaceCodeCaret( studio, BookSide.Revision, "second.xhtml", "Shared note", 2 );
        Settle( studio );
        Execute( studio, "footnote-go-reference" );
        Assert.Equal( "book.xhtml", studio.State.ActivePath );
        Assert.Equal( "r2", studio.State.ViewFor( BookSide.Revision, "book.xhtml" ).Position?.ElementId );

        Execute( studio, "close-document" );
        Assert.Equal( "second.xhtml", studio.State.ActivePath );
        var reopened = PlaceCodeCaret( studio, BookSide.Revision, "book.xhtml", "[2]", 1, "view-split" );
        Assert.Contains( "[2]", reopened.Text, StringComparison.Ordinal );
        Assert.DoesNotContain( "[1]", reopened.Text, StringComparison.Ordinal );
        SaveCapture( studio, "win19-753-reopened-shared-note.png" );
        Execute( studio, "undo" );
        Assert.True( Preserved( studio.Session.Project.After!, edited ) );
        Assert.Contains( "[1]", studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ].Text, StringComparison.Ordinal );
        Assert.True( Preserved( studio.Session.Project.Before!, original ) );
        studio.CloseTestSession();
        return;

        XDocument Read( string path ) => XDocument.Parse( studio.Session.Project.After!.GetDocumentSource( path ) );

        void EditReference( string marker, string label )
        {
            PlaceCodeCaret( studio, BookSide.Revision, "book.xhtml", marker, 2 );
            var asked = new AskedDialog<SourceFootnoteTarget>();
            studio.DialogAnswers.Footnote = ( target, _ ) => asked.Answer( target, new FootnoteEdit( label, "Shared note", "return" ) );
            Execute( studio, "insert-footnote" );
            Assert.True( asked.Request is { Existing: true, References: 2, NotePath: "second.xhtml" } );
            Assert.Equal( marker, asked.Request.Label );
        }
    }
}
