using Xunit;

namespace Vipl.BookProof.Tests;

public sealed partial class CoreSuite
{
    private static SourceStructureResult InlineTextSelection( string source, string first, string last )
    {
        var start = source.IndexOf( first, StringComparison.Ordinal );
        var finish = source.IndexOf( last, start, StringComparison.Ordinal ) + last.Length;
        return new( source, start, finish );
    }

    [ Fact( DisplayName = "Superscript replaces subscript only in the selected text and preserves author links and IDs" ) ]
    public void SuperscriptReplacement()
    {
        var source = XhtmlSource( "<p><a id='anchor' href='#anchor'><sub id='original'>ABČ😀D</sub></a></p>" );
        var start = source.IndexOf( "Č😀", StringComparison.Ordinal );
        var result = SourceInlineFormatting.Toggle( source, start, start + "Č😀".Length, InlineFormat.Superscript, ct: TestContext.Current.CancellationToken );
        var state = SourceInlineFormatting.Inspect( source, start, start + "Č😀".Length, ct: TestContext.Current.CancellationToken );
        Assert.True( state.Common.HasFlag( InlineFormat.Subscript ) );
        var mixedSource = XhtmlSource( "<p><sub>low</sub> and <sup>high</sup></p>" );
        var low = mixedSource.IndexOf( "low", StringComparison.Ordinal );
        var high = mixedSource.IndexOf( "high", StringComparison.Ordinal ) + "high".Length;
        var mixed = SourceInlineFormatting.Inspect( mixedSource, low, high, ct: TestContext.Current.CancellationToken );
        Assert.True( mixed is { Common: InlineFormat.None, Present: ( InlineFormat.Superscript | InlineFormat.Subscript ) } );
        var parsed = XDocument.Parse( result.Text );
        Assert.Equal( "Č😀", parsed.Descendants().Single( element => element.Name.LocalName == "sup" ).Value );
        Assert.True( parsed.Descendants().Where( element => element.Name.LocalName == "sub" ).Select( element => element.Value ).SequenceEqual( [ "AB", "D" ] ) );
        Assert.Equal( 1, parsed.Descendants().Count( element => element.Attribute( "id" )?.Value == "original" ) );
        Assert.Equal( "#anchor", parsed.Descendants().Single( element => element.Name.LocalName == "a" ).Attribute( "href" )?.Value );
    }

    [ Fact( DisplayName = "Format capture reads the first selected text or caret and keeps plain formatting as an explicit empty set" ) ]
    public void CaptureFormat()
    {
        var source = XhtmlSource( "<p><strong><em><u><s>Source</s></u></em></strong> plain</p>" );
        var selection = InlineTextSelection( source, "Source", "plain" );
        const InlineFormat marked = InlineFormat.Bold | InlineFormat.Italic | InlineFormat.Underline | InlineFormat.Strikethrough;
        Assert.True( SourceInlineFormatting.Capture( source, selection.Anchor + 1, selection.Anchor + 1, ct: TestContext.Current.CancellationToken ) == marked );
        Assert.True( SourceInlineFormatting.Capture( source, selection.Active, selection.Anchor, ct: TestContext.Current.CancellationToken ) == marked );
        Assert.Equal( InlineFormat.None, SourceInlineFormatting.Capture( source, selection.Active - 2, selection.Active - 2, ct: TestContext.Current.CancellationToken ) );
    }

    [ Fact( DisplayName = "Clearing mixed nested marks retains links footnotes page markers every ID and the formatting outside a reverse selection" ) ]
    public void ClearMixedFormatting()
    {
        var source = NoteSource( "<p id='paragraph'>before <b id='bold'>Left <i id='italic'><u id='under'><s id='strike'>one <a id='ref' epub:type='noteref' href='#note'>1</a> two</s></u></i> Right</b> after<span id='page' role='doc-pagebreak' aria-label='3'></span></p>" + "<aside id='note' epub:type='footnote'><p>Note</p><a id='back' role='doc-backlink' href='#ref'>return</a></aside>" );
        var start = source.IndexOf( "one ", StringComparison.Ordinal );
        var end = source.IndexOf( " two", StringComparison.Ordinal ) + 4;
        var result = SourceInlineFormatting.Clear( source, end, start, ct: TestContext.Current.CancellationToken );
        var xml = XDocument.Parse( result.Text );
        var text = xml.DescendantNodes().OfType<XText>().ToArray();
        Assert.True( text.Where( node => node.Value is "one " or "1" or " two" ).All( node => DirectMarks( node ) == InlineFormat.None ) );
        Assert.True( text.Where( node => node.Value is "Left " or " Right" ).All( node => DirectMarks( node ).HasFlag( InlineFormat.Bold ) ) );
        Assert.True( ListElement( xml, "ref" ).Name.LocalName == "a" && ListElement( xml, "ref" ).Attribute( "href" )?.Value == "#note" );
        Assert.Equal( "noteref", ListElement( xml, "ref" ).Attribute( XName.Get( "type", NoteNamespace ) )?.Value );
        Assert.True( ListElement( xml, "back" ).Attribute( "href" )?.Value == "#ref" && ListElement( xml, "page" ).Attribute( "aria-label" )?.Value == "3" );
        var ids = xml.Descendants().Attributes( "id" ).Select( attribute => attribute.Value ).ToArray();
        Assert.True( ids.Distinct( StringComparer.Ordinal ).Count() == ids.Length
            && ids.Length == XDocument.Parse( source ).Descendants().Attributes( "id" ).Count() );
        Assert.True( xml.Root!.Value == XDocument.Parse( source ).Root!.Value && result.Anchor > result.Active );
        Assert.EndsWith( source[ source.IndexOf( "<aside", StringComparison.Ordinal ) .. ], result.Text, StringComparison.Ordinal );
    }

    [ Fact( DisplayName = "Format painting replaces existing direct marks exactly while retaining semantic anchors and surrounding source" ) ]
    public void PaintFormat()
    {
        var source = NoteSource( "<p><strong><em>Source</em></strong> <u id='target'><a id='ref' epub:type='noteref' href='#note'>Target</a></u> plain</p><aside id='note' epub:type='footnote'>Note</aside>" );
        var from = source.IndexOf( "Source", StringComparison.Ordinal );
        var formats = SourceInlineFormatting.Capture( source, from, from, ct: TestContext.Current.CancellationToken );
        var start = source.IndexOf( "Target", StringComparison.Ordinal );
        var result = SourceInlineFormatting.Paint( source, start + 6, start, formats, new(), ct: TestContext.Current.CancellationToken );
        var xml = XDocument.Parse( result.Text );
        var target = xml.DescendantNodes().OfType<XText>().Single( text => text.Value == "Target" );
        Assert.True( DirectMarks( target ) == ( InlineFormat.Bold | InlineFormat.Italic ) );
        Assert.True( ListElement( xml, "ref" ).Attribute( "href" )?.Value == "#note" && ListElement( xml, "target" ).Value == "Target" );
        Assert.True( result.Anchor > result.Active && ListElement( xml, "note" ).Value == "Note" );
        result = SourceInlineFormatting.Paint( result.Text, result.Anchor, result.Active, InlineFormat.None, new(), ct: TestContext.Current.CancellationToken );
        xml = XDocument.Parse( result.Text );
        Assert.Equal( InlineFormat.None, DirectMarks( xml.DescendantNodes().OfType<XText>().Single( text => text.Value == "Target" ) ) );
        Assert.True( DirectMarks( xml.DescendantNodes().OfType<XText>().Single( text => text.Value == "Source" ) ) == formats );
    }

    [ Fact( DisplayName = "Clear and paint share draft history and export without changing unrelated archive bytes" ) ]
    public async Task ClearAndPaint()
    {
        var session = await SourceSession();
        var book = session.Project.After!;
        await book.ReplaceDocumentSourceAsync( "book.xhtml", XhtmlSource( "<p id='target'><b id='word'>Alpha</b></p>" ), ct: TestContext.Current.CancellationToken );
        var baseline = book.Resources.ToDictionary( entry => entry.Key, entry => entry.Value );
        var buffer = session.Open( BookSide.Revision, "book.xhtml" );
        var source = buffer.Draft;
        var start = source.IndexOf( "Alpha", StringComparison.Ordinal );
        var result = SourceInlineFormatting.Clear( source, start, start + 5, ct: TestContext.Current.CancellationToken );
        session.UpdateDraft( buffer, result.Text );
        Assert.True( session.UndoDraft( buffer ) && buffer.Draft == source );
        Assert.True( session.RedoDraft( buffer ) && buffer.Draft == result.Text );
        result = SourceInlineFormatting.Paint( result.Text, result.Anchor, result.Active, InlineFormat.Italic | InlineFormat.Strikethrough, new(), ct: TestContext.Current.CancellationToken );
        session.UpdateDraft( buffer, result.Text );
        await session.ApplyDraftsAsync( ct: TestContext.Current.CancellationToken );
        var reloaded = await Book.LoadBytesAsync( "paint.epub", await session.Project.After!.ExportBytesAsync( ct: TestContext.Current.CancellationToken ), ct: TestContext.Current.CancellationToken );
        Assert.True( reloaded.GetDocumentSource( buffer.Path ) == result.Text );
        Assert.True( baseline.Where( entry => entry.Key != buffer.Path ).All( entry => reloaded.Resources[ entry.Key ].SequenceEqual( entry.Value ) ) );
    }

    [ Fact( DisplayName = "Plain-format operations are exact no-ops and invalid boundaries unsupported flags and forbidden marks are refused" ) ]
    public void PlainFormatting()
    {
        var source = XhtmlSource( "<p id='paragraph'>A&amp;😀 plain</p>" );
        var start = source.IndexOf( "plain", StringComparison.Ordinal );
        Assert.True( SourceInlineFormatting.Clear( source, start, start + 5, ct: TestContext.Current.CancellationToken ).Text == source );
        Assert.True( SourceInlineFormatting.Paint( source, start, start + 5, InlineFormat.None, new(), ct: TestContext.Current.CancellationToken ).Text == source );
        SourceRejected( () => SourceInlineFormatting.Clear( source, start, start, ct: TestContext.Current.CancellationToken ) );
        var entity = source.IndexOf( "&amp;", StringComparison.Ordinal ) + 2;
        SourceRejected( () => SourceInlineFormatting.Capture( source, entity, entity, ct: TestContext.Current.CancellationToken ) );
        SourceRejected( () => SourceInlineFormatting.Paint( source, start, start + 5, ( InlineFormat ) 1024, new(), ct: TestContext.Current.CancellationToken ) );
        SourceRejected( () => SourceInlineFormatting.Paint( source, start, start + 5, InlineFormat.Bold, new()
        {
            AllowedElements = ValidationProfile.Set( [] )
        }, ct: TestContext.Current.CancellationToken ) );
    }

    private static InlineFormat DirectMarks( XText text ) => text.Ancestors().Aggregate( InlineFormat.None, ( formats, element ) => formats | InlineFormats.ForTag( element.Name.LocalName ) );
}
