using Vipl.BookProof.BlockEditing.Localization;
using System.Xml.Linq;
using Vipl.BookProof.Core.Localization;

namespace Vipl.BookProof.App.Tests;

internal sealed partial class GuiSuite
{
    private void ListEditing()
    {
        foreach ( var mode in new[] { "view-code", "view-design" } )
        {
            Test( $"{mode} edits list type and nesting with shared draft history and preserved inline markup",
                () => CheckListWorkflow( mode ) );
        }
        Test( "List commands protect Original source and invalid drafts and reject indentation outside a list",
            () =>
        {
            var studio = OpenStudio();
            var original = ListBook();
            var baseline = Snapshot( original );
            Pump( studio.LoadBookAsync( BookSide.Original, original ) );
            Execute( studio, "view-code" );
            var originalCode = studio.Views[ BookSide.Original ].Editors[ "book.xhtml" ];
            originalCode.CaretOffset = originalCode.Text.IndexOf( "Alpha", StringComparison.Ordinal );
            originalCode.TextArea.Focus();
            var source = originalCode.Text;
            Execute( studio, "list" );
            Check( originalCode.Text == source && originalCode.IsReadOnly && Preserved( original, baseline ) );
            Pump( studio.LoadBookAsync( BookSide.Revision, ListBook() ) );
            Execute( studio, "view-code" );
            var code = studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ];
            var buffer = studio.Session.Open( BookSide.Revision, "book.xhtml" );
            code.Text = "<html";
            Execute( studio, "ordered-list" );
            Check( buffer is { Draft: "<html", Error: not null } );
            Execute( studio, "undo" );
            code.CaretOffset = code.Text.IndexOf( "Alpha", StringComparison.Ordinal );
            code.TextArea.Focus();
            var before = buffer.Draft;
            // #646 and c6cc7615. On 6eec3d85 the palette still offered nesting in plain paragraphs.
            Settle( studio );
            Check( studio.CommandUnavailable( "list" ) is null && studio.CommandUnavailable( "ordered-list" ) is null );
            Check( studio.CommandUnavailable( "indent-list" ) == BlockEditingErrors.SelectListItemsToChangeNesting );
            Check( studio.CommandUnavailable( "outdent-list" ) == BlockEditingErrors.SelectListItemsToChangeNesting );
            Execute( studio, "indent-list" );
            Check( buffer.Draft == before && !buffer.Modified );
        } );
    }

    private void CheckListWorkflow( string mode )
    {
        var studio = OpenStudio( "edit" );
        var book = ListBook();
        var baseline = Snapshot( book );
        Pump( studio.LoadBookAsync( BookSide.Revision, book ) );
        Execute( studio, "view-code" );
        var code = studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ];
        var first = code.Text.IndexOf( "Alpha", StringComparison.Ordinal );
        var last = code.Text.IndexOf( "Beta", StringComparison.Ordinal ) + 4;
        new SourceSelection( last, first ).Restore( code, true );
        ClickListCommand( studio, "list" );
        var buffer = ModifiedValidDraft( studio, "book.xhtml" );
        var xml = XDocument.Parse( buffer.Draft, LoadOptions.PreserveWhitespace );
        Check( InsideElement( xml, "a", "ul" ) );
        Execute( studio, mode );
        if ( mode == "view-code" )
        {
            code = studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ];
            code.Select( code.Text.IndexOf( "Beta", StringComparison.Ordinal ) + 1, 0 );
            code.TextArea.Focus();
        }
        else
        {
            var block = studio.Views[ BookSide.Revision ].DesignBlocks.Single( item => item.Value.Tag is DocumentLocation { ElementId: "b" } ).Value;
            ( ( EditableDesignParagraph ) block ).OpenEditor( 1, 1 );
        }
        ClickListCommand( studio, "indent-list" );
        xml = XDocument.Parse( buffer.Draft, LoadOptions.PreserveWhitespace );
        var alpha = GuiListElement( xml, "a" ).Ancestors().First( element => element.Name.LocalName == "li" );
        var beta = GuiListElement( xml, "b" ).Ancestors().First( element => element.Name.LocalName == "li" );
        Check( beta.Parent?.Parent == alpha && buffer.Error is null );
        if ( mode == "view-code" )
        {
            Check( ReferenceEquals( code, studio.Views[ BookSide.Revision ].Editors[ "book.xhtml" ] ) );
        }
        ClickListCommand( studio, "outdent-list" );
        xml = XDocument.Parse( buffer.Draft, LoadOptions.PreserveWhitespace );
        alpha = GuiListElement( xml, "a" ).Ancestors().First( element => element.Name.LocalName == "li" );
        beta = GuiListElement( xml, "b" ).Ancestors().First( element => element.Name.LocalName == "li" );
        Check( alpha.Parent == beta.Parent );
        ClickListCommand( studio, "ordered-list" );
        xml = XDocument.Parse( buffer.Draft, LoadOptions.PreserveWhitespace );
        Check( InsideElement( xml, "b", "ol" ) );
        ClickListCommand( studio, "list" );
        var beforeRemoval = buffer.Draft;
        ClickListCommand( studio, "list" );
        xml = XDocument.Parse( buffer.Draft, LoadOptions.PreserveWhitespace );
        Check( !InsideElement( xml, "b", "li" ) );
        var removed = buffer.Draft;
        Execute( studio, "undo" );
        Check( buffer.Draft == beforeRemoval );
        Execute( studio, "redo" );
        Check( buffer.Draft == removed && Preserved( book, baseline ) );
        Execute( studio, "apply-drafts" );
        Check( !buffer.Modified && studio.Session.Project.After!.GetDocumentSource( buffer.Path ) == removed );
        Check( GuiListElement( xml, "mark" ).Name.LocalName == "strong" );
        Check( GuiListElement( xml, "link" ).Attribute( "href" )?.Value == "#a" );
        Check( baseline.Where( item => item.Key != buffer.Path ).All( item => studio.Session.Project.After!.Resources[ item.Key ].SequenceEqual( item.Value ) ) );
        studio.CloseTestSession();
    }

    private static void ClickListCommand( StudioWindow studio, string id )
    {
        var button = studio.Commands[ id ].OfType<Button>().First();
        if ( !button.IsEnabled )
        {
            throw new CheckFailedException( "List command is disabled: " + id );
        }
        button.RaiseEvent( new RoutedEventArgs( Button.ClickEvent ) );
        Pump( studio.CommandTask );
    }

    private Book ListBook()
    {
        var book = Sample( "revision.epub" );
        Pump( book.ReplaceDocumentSourceAsync( "book.xhtml", "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Lists</title></head><body><p id='a'>Alpha <strong id='mark'>bold</strong></p><p id='b'>Beta <a id='link' href='#a'>link</a></p></body></html>" ) );
        return book;
    }

    private static XElement GuiListElement( XContainer xml, string id ) => xml.Descendants().Single( element => ( string? ) element.Attribute( "id" ) == id );

    // Shared by the list, ordered list and list removal steps of the list workflow: one owner for asking whether the
    // element with an id lies inside an element of a given name, required by the duplicate-code gate (scripts/check_clones.py);
    // owner request 2026-12-06 to refactor instead of extending the test clone list.
    private static bool InsideElement( XContainer xml, string id, string name ) => GuiListElement( xml, id ).Ancestors().Any( element => element.Name.LocalName == name );
}
