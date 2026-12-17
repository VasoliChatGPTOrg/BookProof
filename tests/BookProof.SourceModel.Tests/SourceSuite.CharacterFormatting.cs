using Xunit;

namespace Vipl.BookProof.SourceModel.Tests;

public sealed partial class SourceSuite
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
        var reference = ListElement( xml, "ref" );
        Assert.Equal( "a", reference.Name.LocalName );
        Assert.Equal( "#note", reference.Attribute( "href" )?.Value );
        Assert.Equal( "noteref", reference.Attribute( XName.Get( "type", NoteNamespace ) )?.Value );
        Assert.True( ListElement( xml, "back" ).Attribute( "href" )?.Value == "#ref" && ListElement( xml, "page" ).Attribute( "aria-label" )?.Value == "3" );
        var ids = xml.Descendants().Attributes( "id" ).Select( attribute => attribute.Value ).ToArray();
        Assert.True( ids.Distinct( StringComparer.Ordinal ).Count() == ids.Length
            && ids.Length == XDocument.Parse( source ).Descendants().Attributes( "id" ).Count() );
        Assert.True( xml.Root!.Value == XDocument.Parse( source ).Root!.Value && result.Anchor > result.Active );
        Assert.EndsWith( source[ source.IndexOf( "<aside", StringComparison.Ordinal ) .. ], result.Text, StringComparison.Ordinal );
    }

    private static InlineFormat DirectMarks( XText text ) => text.Ancestors().Aggregate( InlineFormat.None, ( formats, element ) => formats | InlineFormats.ForTag( element.Name.LocalName ) );
}
