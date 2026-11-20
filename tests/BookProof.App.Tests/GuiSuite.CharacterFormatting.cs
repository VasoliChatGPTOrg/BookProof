using System.Xml.Linq;

internal sealed partial class GuiSuite
{
    private void CharacterFormatting()
    {
        foreach ( var view in new[] { "view-code", "view-design" } )
        {
            Test( $"{view} copies applies and clears direct inline formatting without losing links notes IDs or shared Undo",
                () => CheckCharacterFormatting( view ) );
        }
        Test( "The format painter can read Original XHTML while its clear and apply actions keep Original read-only",
            () =>
        {
            var studio = OpenStudio( "edit" );
            var original = CharacterFormattingBook();
            var baseline = Snapshot( original );
            Pump( studio.LoadBookAsync( BookSide.Original, original ) );
            Execute( studio, "view-code" );
            SelectCharacterText( studio, "view-code", "from", "Source", 1, 1 );
            Execute( studio, "copy-formatting" );
            SelectCharacterText( studio, "view-code", "to", "Target", 6, 0 );
            var code = studio.Views[ BookSide.Original ].Editors[ "book.xhtml" ];
            var before = code.Text;
            Execute( studio, "clear-formatting", "apply-formatting" );
            Check( code.IsReadOnly && code.Text == before && Preserved( original, baseline ) );
            Pump( studio.LoadBookAsync( BookSide.Revision, CharacterFormattingBook() ) );
            Execute( studio, "view-code" );
            SelectCharacterText( studio, "view-code", "to", "Target", 6, 0 );
            Execute( studio, "apply-formatting" );
            var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
            Check( InlineWordHasFormat( buffer.Draft, "Target", InlineFormat.Bold ) && InlineWordHasFormat( buffer.Draft, "Target", InlineFormat.Italic ) );
            Check( !InlineWordHasFormat( buffer.Draft, "Target", InlineFormat.Underline ) && Preserved( original, baseline ) );
            studio.CloseTestSession();
        } );
        Test( "Clearing plain text adds no Undo entry and copying plain formatting remains an applicable painter value",
            () =>
        {
            var studio = OpenStudio( "edit" );
            Pump( studio.LoadBookAsync( BookSide.Revision, CharacterFormattingBook() ) );
            Execute( studio, "view-code" );
            SelectCharacterText( studio, "view-code", "plain", "Plain", 0, 5 );
            var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
            var source = buffer.Draft;
            Check( studio.SearchCommandsFor( "formatting" ).Single( command => command.Id == "apply-formatting" ).DisabledReason is not null );
            Execute( studio, "clear-formatting" );
            Check( buffer.Draft == source && !buffer.Modified && !buffer.CanUndo && studio.GlobalStatus.Text == UiText.ContentSelectionUnchanged );
            Execute( studio, "copy-formatting" );
            SelectCharacterText( studio, "view-code", "to", "Target", 0, 6 );
            Execute( studio, "apply-formatting" );
            Check( buffer.Modified && !InlineWordHasFormat( buffer.Draft, "Target", InlineFormat.Underline ) );
            studio.CloseTestSession();
        } );
    }

    private void CheckCharacterFormatting( string view )
    {
        var studio = OpenStudio( "edit" );
        var original = CharacterFormattingBook();
        var baseline = Snapshot( original );
        Pump( studio.LoadBookAsync( BookSide.Original, original ) );
        Pump( studio.LoadBookAsync( BookSide.Revision, CharacterFormattingBook() ) );
        Execute( studio, view );
        SelectCharacterText( studio, view, "from", "Source", 1, 1 );
        Execute( studio, "copy-formatting" );
        SelectCharacterText( studio, view, "to", "Target", 6, 0 );
        var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
        var before = buffer.Draft;
        Execute( studio, "apply-formatting" );
        var painted = buffer.Draft;
        Check( InlineWordHasFormat( painted, "Target", InlineFormat.Bold ) && InlineWordHasFormat( painted, "Target", InlineFormat.Italic ) );
        Check( !InlineWordHasFormat( painted, "Target", InlineFormat.Underline ) );
        Check( studio.State.ViewFor( BookSide.Revision, buffer.Path ).Selection?.Direction == SelectionDirection.Backward );
        Execute( studio, "undo" );
        Check( buffer.Draft == before );
        Execute( studio, "redo", "clear-formatting" );
        var cleared = buffer.Draft;
        foreach ( var format in InlineFormats.Individual )
        {
            Check( !InlineWordHasFormat( cleared, "Target", format ) );
        }
        var xml = XDocument.Parse( cleared );
        Check( GuiListElement( xml, "ref" ).Attribute( "href" )?.Value == "#note" && GuiListElement( xml, "note" ).Attribute( "role" )?.Value == "doc-footnote" );
        Check( GuiListElement( xml, "word" ).Value == "Target" && GuiListElement( xml, "page" ).Attribute( "aria-label" )?.Value == "3" );
        var ids = xml.Descendants().Attributes( "id" ).Select( attribute => attribute.Value ).ToArray();
        Check( ids.Distinct().Count() == ids.Length && InlineWordHasFormat( cleared, "Source", InlineFormat.Bold ) );
        Execute( studio, "undo" );
        Check( buffer.Draft == painted && Preserved( original, baseline ) );
        Execute( studio, "redo", "apply-drafts", "view-split" );
        Check( buffer.Draft == cleared && studio.Session.Project.After!.GetDocumentSource( buffer.Path ) == cleared );
        studio.CloseTestSession();
    }

    private void SelectCharacterText( StudioWindow studio, string view, string id, string word, int anchor, int active )
    {
        if ( view == "view-code" )
        {
            var code = studio.Views[ studio.State.ActiveSide ].Editors[ "book.xhtml" ];
            var offset = code.Text.IndexOf( word, StringComparison.Ordinal );
            new SourceSelection( offset + anchor, offset + active ).Restore( code, true );
            return;
        }
        var paragraph = ( EditableDesignParagraph ) studio.Views[ studio.State.ActiveSide ].DesignBlocks.Single( item => item.Value.Tag is DocumentLocation location && location.ElementId == id ).Value;
        paragraph.OpenEditor( anchor, active );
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
