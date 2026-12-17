using System.Xml.Linq;
using Vipl.BookProof.Core;
using Vipl.BookProof.Core.Markup;
using Xunit;

namespace Vipl.BookProof.BlockEditing.Tests;

// #650 and #667. Preserve the original CoreSuite.ListEditing cases and assertions with their owner.
public sealed partial class BlockEditingSuite
{
    [ Fact( DisplayName = "List creation wraps selected paragraphs while retaining inline markup anchors comments and outside source" ) ]
    public void WrapsParagraphs()
    {
        foreach ( var edit in new[] { ListEdit.Unordered, ListEdit.Ordered }

        )
        {
            var source = XhtmlSource( "<p id='a' lang='sr'>Alpha <strong>č&amp;😀</strong></p><!-- exact --><p id='b'><a href='#outside'>Beta</a></p><p id='outside' data-keep='exact'>Untouched</p>" );
            var start = source.IndexOf( "Alpha", StringComparison.Ordinal );
            var end = source.IndexOf( "Beta", StringComparison.Ordinal ) + 4;
            var result = SourceLists.Apply( source, end, start, edit, ct: TestContext.Current.CancellationToken );
            var xml = XDocument.Parse( result.Text, LoadOptions.PreserveWhitespace );
            var list = xml.Descendants().Single( element => element.Name.LocalName == ( edit == ListEdit.Ordered ? "ol" : "ul" ) );
            Assert.True( list.Elements().Count() == 2 && list.Elements().All( element => element.Name.LocalName == "li" ) );
            Assert.True( ListElement( xml, "a" ).Name.LocalName == "p" && ListElement( xml, "a" ).Attribute( "lang" )?.Value == "sr" );
            Assert.True( ListElement( xml, "b" ).Descendants().Single( element => element.Name.LocalName == "a" ).Attribute( "href" )?.Value == "#outside" );
            Assert.True( list.DescendantNodes().OfType<XComment>().Single().Value == " exact " );
            Assert.True( result.Text.Contains( "<p id='outside' data-keep='exact'>Untouched</p>", StringComparison.Ordinal ) );
            Assert.True( result.Anchor > result.Active );
            Assert.True( result.Active == result.Text.IndexOf( "Alpha", StringComparison.Ordinal ), "The range must start at the original selected text" );
            Assert.True( result.Anchor == result.Text.IndexOf( "Beta", StringComparison.Ordinal ) + 4, "The range must end at the original selected text" );
            using var model = new DesignDocument( result.Text );
            Assert.True( model.LocationAtSource( BookSide.Revision, "book.xhtml", result.Active ).ElementId == "a" );
            Assert.True( model.LocationAtSource( BookSide.Revision, "book.xhtml", result.Anchor ).ElementId == "b" );
            var removed = SourceLists.Apply( result.Text, result.Anchor, result.Active, edit, ct: TestContext.Current.CancellationToken );
            var unlisted = XDocument.Parse( removed.Text, LoadOptions.PreserveWhitespace );
            Assert.True( ListElement( unlisted, "a" ).Parent == ListElement( unlisted, "b" ).Parent );
            Assert.True( removed.Active == removed.Text.IndexOf( "Alpha", StringComparison.Ordinal ) );
            Assert.True( removed.Anchor == removed.Text.IndexOf( "Beta", StringComparison.Ordinal ) + 4 );
        }
    }

    [ Fact( DisplayName = "Partial list type changes preserve untouched counters and keep every author identity unique" ) ]
    public void RetainsCounters()
    {
        var source = XhtmlSource( "<ol id='list' class='author' start='5' type='A'><li id='a'>Alpha</li><li id='b' value='9'>Beta <em id='em'>marked</em></li><li id='c'>Gamma</li></ol>" );
        var caret = source.IndexOf( "Beta", StringComparison.Ordinal ) + 1;
        var result = SourceLists.Apply( source, caret, caret, ListEdit.Unordered, ct: TestContext.Current.CancellationToken );
        var xml = XDocument.Parse( result.Text, LoadOptions.PreserveWhitespace );
        var container = ListElement( xml, "list" );
        Assert.True( container.Name.LocalName == "div" && container.Attribute( "class" )?.Value == "author" );
        var lists = container.Elements().ToArray();
        Assert.True( lists.Select( element => element.Name.LocalName ).SequenceEqual( new[] { "ol", "ul", "ol" } ) );
        Assert.True( lists[ 0 ].Attribute( "start" )?.Value == "5" && lists[ 2 ].Attribute( "start" )?.Value == "10" );
        Assert.True( lists[ 0 ].Attribute( "type" )?.Value == "A" && lists[ 2 ].Attribute( "type" )?.Value == "A" );
        Assert.True( ListElement( xml, "b" ).Attribute( "value" ) is null && ListElement( xml, "em" ).Name.LocalName == "em" );
        Assert.True( xml.Descendants().Attributes( "id" ).Select( attribute => attribute.Value ).Distinct().Count() == 5 );
        result = SourceLists.Apply( result.Text, result.Anchor, result.Active, ListEdit.Unordered, ct: TestContext.Current.CancellationToken );
        xml = XDocument.Parse( result.Text, LoadOptions.PreserveWhitespace );
        Assert.True( ListElement( xml, "b" ).Name.LocalName == "p" && xml.Descendants().All( element => element.Name.LocalName != "ul" ) );
    }

    [ Fact( DisplayName = "Indent and outdent preserve nested item identities and keep the parent's own text as an editable paragraph" ) ]
    public void PreservesNestedIdentity()
    {
        var source = XhtmlSource( "<ul id='list'><li id='a'>Alpha</li><li id='b'>Beta <em id='mark'>emphasis</em></li><li id='c'>Gamma</li></ul>" );
        var caret = source.IndexOf( "Beta", StringComparison.Ordinal ) + 2;
        var indented = SourceLists.Apply( source, caret, caret, ListEdit.Indent, ct: TestContext.Current.CancellationToken );
        var xml = XDocument.Parse( indented.Text, LoadOptions.PreserveWhitespace );
        Assert.True( ListElement( xml, "b" ).Parent?.Parent == ListElement( xml, "a" ) );
        Assert.True( ListElement( xml, "a" ).Elements().First().Name.LocalName == "p" );
        Assert.True( ListElement( xml, "mark" ).Value == "emphasis" );
        var outdented = SourceLists.Apply( indented.Text, indented.Anchor, indented.Active, ListEdit.Outdent, ct: TestContext.Current.CancellationToken );
        xml = XDocument.Parse( outdented.Text, LoadOptions.PreserveWhitespace );
        Assert.True( ListElement( xml, "b" ).Parent == ListElement( xml, "list" ) );
        Assert.True( ListElement( xml, "list" ).Elements().Select( element => ( string? ) element.Attribute( "id" ) ).SequenceEqual( new[] { "a", "b", "c" } ) );
        Assert.True( ListElement( xml, "mark" ).Parent == ListElement( xml, "b" ) );
    }

    [ Fact( DisplayName = "Outdenting a nested item retains its following siblings as a nested group and preserves deeper lists" ) ]
    public void KeepsFollowingSiblings()
    {
        var source = XhtmlSource( "<ul id='main'><li id='a'>Alpha<ul id='nested'><li id='b'>Beta</li><li id='c'>Gamma<ul id='deep'><li id='d'>Deep</li></ul></li></ul></li><li id='e'>Last</li></ul>" );
        var caret = source.IndexOf( "Beta", StringComparison.Ordinal ) + 2;
        var result = SourceLists.Apply( source, caret, caret, ListEdit.Outdent, ct: TestContext.Current.CancellationToken );
        var xml = XDocument.Parse( result.Text, LoadOptions.PreserveWhitespace );
        Assert.True( ListElement( xml, "b" ).Parent == ListElement( xml, "main" ) );
        Assert.True( ListElement( xml, "c" ).Parent?.Parent == ListElement( xml, "b" ) );
        Assert.True( ListElement( xml, "d" ).Parent == ListElement( xml, "deep" ) );
        Assert.True( ListElement( xml, "nested" ).Name.LocalName == "div" );
        Assert.True( ListElement( xml, "a" ).Value == "Alpha" && ListElement( xml, "b" ).Value == "BetaGammaDeep" );
    }

    [ Fact( DisplayName = "List guards retain trailing content and reject invalid nesting targets" ) ]
    public void RejectsInvalidNesting()
    {
        foreach ( var ( body, text, edit ) in new[]
        {
            ( "<ul><li>First</li><li>Next</li></ul>", "First", ListEdit.Indent ),
            ( "<ul><li>Parent<ul><li>Nested</li></ul><p>Trailing content</p></li></ul>", "Nested", ListEdit.Outdent ),
            ( "<p>Plain</p>", "Plain", ListEdit.Indent )
        }

        )
        {
            var source = XhtmlSource( body );
            var caret = source.IndexOf( text, StringComparison.Ordinal ) + 1;
            var rejected = false;
            try
            {
                SourceLists.Apply( source, caret, caret, edit, ct: TestContext.Current.CancellationToken );
            }
            catch ( InvalidDataException )
            {
                rejected = true;
            }

            Assert.True( rejected );
        }

        Assert.True( ListNumbering.Ordinals( "5", true, [ null, "2", null ] ).SequenceEqual( new long[] { 5, 2, 1 } ) );
    }

    // Issue #16 (EDIT-05): list edits share draft Undo history and export valid XHTML without changing unrelated resources.
    // Issue #500 (TD-53): the exported source was parsed and the result dropped; the parsed root is checked now.
    [ Fact( DisplayName = "List edits share draft Undo history and export valid XHTML without changing unrelated EPUB resources" ) ]
    public async Task SharesDraftHistory()
    {
        var book = await LoadSourceSample( "revision.epub" );
        var source = XhtmlSource( "<p id='a'>Alpha</p><p id='b'>Beta</p>" );
        await book.ReplaceDocumentSourceAsync( "book.xhtml", source, ct: TestContext.Current.CancellationToken );
        var original = book.Resources.ToDictionary( item => item.Key, item => item.Value );
        var session = new EditingSession();
        session.SetBook( BookSide.Revision, book );
        var buffer = session.Open( BookSide.Revision, "book.xhtml" );
        var result = SourceLists.Apply( source, source.IndexOf( "Alpha", StringComparison.Ordinal ), source.IndexOf( "Beta", StringComparison.Ordinal ) + 4, ListEdit.Ordered, ct: TestContext.Current.CancellationToken );
        session.UpdateDraft( buffer, result.Text );
        var created = result.Text;
        var caret = created.IndexOf( "Beta", StringComparison.Ordinal ) + 2;
        result = SourceLists.Apply( created, caret, caret, ListEdit.Indent, ct: TestContext.Current.CancellationToken );
        session.UpdateDraft( buffer, result.Text );
        Assert.True( buffer.Error is null && book.GetDocumentSource( buffer.Path ) == source );
        Assert.True( session.UndoDraft( buffer ) && buffer.Draft == created );
        Assert.True( session.RedoDraft( buffer ) && buffer.Draft == result.Text );
        await session.ApplyDraftsAsync( ct: TestContext.Current.CancellationToken );
        var reloaded = await Book.LoadBytesAsync( "lists.epub", await session.Project.After!.ExportBytesAsync( ct: TestContext.Current.CancellationToken ), ct: TestContext.Current.CancellationToken );
        CheckXhtmlDocument( reloaded.GetDocumentSource( buffer.Path ) );
        Assert.True( original.Where( item => item.Key != buffer.Path ).All( item => reloaded.Resources[ item.Key ].SequenceEqual( item.Value ) ) );
    }
}
