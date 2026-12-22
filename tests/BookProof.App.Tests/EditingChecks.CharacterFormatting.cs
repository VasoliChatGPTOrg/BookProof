using System.Xml.Linq;

namespace Vipl.BookProof.App.Tests;

public sealed partial class EditingChecks
{
    [ AvaloniaFact( DisplayName = "The format painter can read Original XHTML while its clear and apply actions keep Original read-only" ) ]
    public void FormatPainterCanReadOriginalXhtml()
    {
        var studio = OpenStudio( "edit" );
        var ( original, baseline ) = LoadSnapshot( studio, BookSide.Original, CharacterFormattingBook() );
        Execute( studio, "view-code" );
        SelectCharacterText( studio, "view-code", "from", "Source", 1, 1 );
        Execute( studio, "copy-formatting" );
        SelectCharacterText( studio, "view-code", "to", "Target", 6, 0 );
        var code = studio.Views[ BookSide.Original ].Editors[ "book.xhtml" ];
        var before = code.Text;
        Execute( studio, "clear-formatting", "apply-formatting" );
        Assert.True( code.IsReadOnly && code.Text == before && Preserved( original, baseline ) );
        Pump( studio.LoadBookAsync( BookSide.Revision, CharacterFormattingBook() ) );
        Execute( studio, "view-code" );
        SelectCharacterText( studio, "view-code", "to", "Target", 6, 0 );
        Execute( studio, "apply-formatting" );
        var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
        Assert.True( InlineWordHasFormat( buffer.Draft, "Target", InlineFormat.Bold ) && InlineWordHasFormat( buffer.Draft, "Target", InlineFormat.Italic ) );
        Assert.True( !InlineWordHasFormat( buffer.Draft, "Target", InlineFormat.Underline ) && Preserved( original, baseline ) );
    }

    [ AvaloniaFact( DisplayName = "Clearing plain text adds no Undo entry and copying plain formatting remains an applicable painter value" ) ]
    public void ClearingPlainTextAddsNoUndoEntry()
    {
        var studio = OpenRevision( CharacterFormattingBook() );
        Execute( studio, "view-code" );
        SelectCharacterText( studio, "view-code", "plain", "Plain", 0, 5 );
        var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
        var source = buffer.Draft;
        Assert.True( studio.SearchCommandsFor( "formatting" ).Single( command => command.Id == "apply-formatting" ).DisabledReason is not null );
        Execute( studio, "clear-formatting" );
        Assert.True( buffer.Draft == source && buffer is { Modified: false, CanUndo: false } && studio.GlobalStatus.Text == SourceEditingText.ContentSelectionUnchanged );
        Execute( studio, "copy-formatting" );
        SelectCharacterText( studio, "view-code", "to", "Target", 0, 6 );
        Execute( studio, "apply-formatting" );
        Assert.True( buffer.Modified && !InlineWordHasFormat( buffer.Draft, "Target", InlineFormat.Underline ) );
    }

    [ AvaloniaTheory( DisplayName = "Direct inline formatting is copied applied and cleared without losing links notes IDs or shared Undo" ) ]
    [ InlineData( "view-code" ), InlineData( "view-design" ) ]
    public void CheckCharacterFormatting( string view )
    {
        var studio = OpenStudio( "edit" );
        var ( original, baseline ) = LoadSnapshot( studio, BookSide.Original, CharacterFormattingBook() );
        Pump( studio.LoadBookAsync( BookSide.Revision, CharacterFormattingBook() ) );
        Execute( studio, view );
        SelectCharacterText( studio, view, "from", "Source", 1, 1 );
        Execute( studio, "copy-formatting" );
        SelectCharacterText( studio, view, "to", "Target", 6, 0 );
        var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
        var before = buffer.Draft;
        Execute( studio, "apply-formatting" );
        var painted = buffer.Draft;
        Assert.True( InlineWordHasFormat( painted, "Target", InlineFormat.Bold ) && InlineWordHasFormat( painted, "Target", InlineFormat.Italic ) );
        Assert.False( InlineWordHasFormat( painted, "Target", InlineFormat.Underline ) );
        Assert.Equal( SelectionDirection.Backward, studio.State.ViewFor( BookSide.Revision, buffer.Path ).Selection?.Direction );
        Execute( studio, "undo" );
        Assert.True( buffer.Draft == before );
        Execute( studio, "redo", "clear-formatting" );
        var cleared = buffer.Draft;
        foreach ( var format in InlineFormats.Individual )
        {
            Assert.False( InlineWordHasFormat( cleared, "Target", format ) );
        }
        var xml = XDocument.Parse( cleared );
        Assert.True( GuiListElement( xml, "ref" ).Attribute( "href" )?.Value == "#note" && GuiListElement( xml, "note" ).Attribute( "role" )?.Value == "doc-footnote" );
        Assert.True( GuiListElement( xml, "word" ).Value == "Target" && GuiListElement( xml, "page" ).Attribute( "aria-label" )?.Value == "3" );
        var ids = xml.Descendants().Attributes( "id" ).Select( attribute => attribute.Value ).ToArray();
        Assert.True( ids.Distinct().Count() == ids.Length && InlineWordHasFormat( cleared, "Source", InlineFormat.Bold ) );
        Execute( studio, "undo" );
        Assert.True( buffer.Draft == painted && Preserved( original, baseline ) );
        Execute( studio, "redo", "apply-drafts", "view-split" );
        Assert.True( buffer.Draft == cleared && studio.Session.Project.After!.GetDocumentSource( buffer.Path ) == cleared );
    }

    private Book CharacterFormattingBook()
    {
        var book = LinkBook();
        const string source = "<html xmlns='http://www.w3.org/1999/xhtml' xmlns:epub='http://www.idpf.org/2007/ops'><head><title>Formats</title></head><body>" +
            "<p id='from'><strong><em>Source</em></strong></p><p id='to'><u id='word'>Target</u> <a id='ref' epub:type='noteref' href='#note'>1</a><span id='page' role='doc-pagebreak' aria-label='3'></span></p>" +
            "<p id='plain'>Plain</p><aside id='note' role='doc-footnote'><p>Note</p><a role='doc-backlink' href='#ref'>return</a></aside></body></html>";
        Pump( book.ReplaceDocumentSourceAsync( "book.xhtml", source ) );
        return book;
    }
}
