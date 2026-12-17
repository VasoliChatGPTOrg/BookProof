using Xunit;

namespace Vipl.BookProof.Projects.Tests;

public sealed partial class ProjectSuite
{
    [ Fact( DisplayName = "Format painting replaces existing direct marks exactly while retaining semantic anchors and surrounding source" ) ]
    public void PaintFormat()
    {
        var source = NoteSource( "<p><strong><em>Source</em></strong> <u id='target'><a id='ref' epub:type='noteref' href='#note'>Target</a></u> plain</p><aside id='note' epub:type='footnote'>Note</aside>" );
        var from = source.IndexOf( "Source", StringComparison.Ordinal );
        var formats = SourceInlineFormatting.Capture( source, from, from, ct: TestContext.Current.CancellationToken );
        var start = source.IndexOf( "Target", StringComparison.Ordinal );
        var result = ProfileFormatting.Paint( source, start + 6, start, formats, new(), ct: TestContext.Current.CancellationToken );
        var xml = XDocument.Parse( result.Text );
        var target = xml.DescendantNodes().OfType<XText>().Single( text => text.Value == "Target" );
        Assert.True( DirectMarks( target ) == ( InlineFormat.Bold | InlineFormat.Italic ) );
        Assert.True( ListElement( xml, "ref" ).Attribute( "href" )?.Value == "#note" && ListElement( xml, "target" ).Value == "Target" );
        Assert.True( result.Anchor > result.Active && ListElement( xml, "note" ).Value == "Note" );
        result = ProfileFormatting.Paint( result.Text, result.Anchor, result.Active, InlineFormat.None, new(), ct: TestContext.Current.CancellationToken );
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
        var baseline = book.Resources.ToDictionary( entry => entry.Key, entry => entry.Value.ToArray() );
        var buffer = session.Open( BookSide.Revision, "book.xhtml" );
        var source = buffer.Draft;
        var start = source.IndexOf( "Alpha", StringComparison.Ordinal );
        var result = SourceInlineFormatting.Clear( source, start, start + 5, ct: TestContext.Current.CancellationToken );
        session.UpdateDraft( buffer, result.Text );
        AssertDraftHistory( session, buffer, source, result.Text );
        result = ProfileFormatting.Paint( result.Text, result.Anchor, result.Active, InlineFormat.Italic | InlineFormat.Strikethrough, new(), ct: TestContext.Current.CancellationToken );
        session.UpdateDraft( buffer, result.Text );
        var reloaded = await ApplyAndCheckExportAsync( session, buffer, result.Text, "paint.epub" );
        Assert.True( baseline.Where( entry => entry.Key != buffer.Path ).All( entry => reloaded.Resources[ entry.Key ].SequenceEqual( entry.Value ) ) );
    }

    [ Fact( DisplayName = "Plain-format operations are exact no-ops and invalid boundaries unsupported flags and forbidden marks are refused" ) ]
    public void PlainFormatting()
    {
        var source = XhtmlSource( "<p id='paragraph'>A&amp;😀 plain</p>" );
        var start = source.IndexOf( "plain", StringComparison.Ordinal );
        Assert.True( SourceInlineFormatting.Clear( source, start, start + 5, ct: TestContext.Current.CancellationToken ).Text == source );
        Assert.True( ProfileFormatting.Paint( source, start, start + 5, InlineFormat.None, new(), ct: TestContext.Current.CancellationToken ).Text == source );
        SourceRejected( () => SourceInlineFormatting.Clear( source, start, start, ct: TestContext.Current.CancellationToken ) );
        var entity = source.IndexOf( "&amp;", StringComparison.Ordinal ) + 2;
        SourceRejected( () => SourceInlineFormatting.Capture( source, entity, entity, ct: TestContext.Current.CancellationToken ) );
        SourceRejected( () => ProfileFormatting.Paint( source, start, start + 5, ( InlineFormat ) 1024, new(), ct: TestContext.Current.CancellationToken ) );
        SourceRejected( () => ProfileFormatting.Paint( source, start, start + 5, InlineFormat.Bold, new()
        {
            AllowedElements = ValidationProfile.Set( [] )
        }, ct: TestContext.Current.CancellationToken ) );
    }

    private static InlineFormat DirectMarks( XText text ) => text.Ancestors().Aggregate( InlineFormat.None, ( formats, element ) => formats | InlineFormats.ForTag( element.Name.LocalName ) );
}
