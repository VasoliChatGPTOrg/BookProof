using Xunit;

namespace Vipl.BookProof.Projects.Tests;

public sealed partial class ProjectSuite
{

    // Issue #14 (EDIT-02): inline formatting behaves consistently for mixed selections; this protects formatting
    // across paragraph text, namespace prefixes and the draft history entry.
    [ Fact( DisplayName = "Inline formatting crosses paragraph text preserves namespace prefixes and stays in draft history" ) ]
    public async Task InlineFormatHistory()
    {
        const string source = "<h:html xmlns:h='http://www.w3.org/1999/xhtml'><h:head><h:title>Test</h:title></h:head><h:body><h:p id='a'>First</h:p><!-- exact --><h:p id='b'>Second</h:p></h:body></h:html>";
        var ( book, session, buffer ) = await EditingSampleAsync( "book.xhtml", source, TestContext.Current.CancellationToken );
        var result = SourceInlineFormatting.Toggle( source, source.IndexOf( "First", StringComparison.Ordinal ), source.IndexOf( "Second", StringComparison.Ordinal ) + 6, InlineFormat.Bold, ct: TestContext.Current.CancellationToken );
        session.UpdateDraft( buffer, result.Text );
        Assert.True( buffer.Error is null && buffer.Modified && book.GetDocumentSource( buffer.Path ) == source );
        var xml = XDocument.Parse( result.Text, LoadOptions.PreserveWhitespace );
        Assert.Equal( 2, xml.Descendants( XName.Get( "b", "http://www.w3.org/1999/xhtml" ) ).Count() );
        Assert.Contains( "<!-- exact -->", result.Text, StringComparison.Ordinal );
        AssertDraftHistory( session, buffer, source, result.Text );
        var reloaded = await ApplyAndCheckExportAsync( session, buffer, result.Text, "formatted.epub" );
        Assert.True( Inspector.Inspect( reloaded, session.Project.Profile, cancellationToken: TestContext.Current.CancellationToken ).All( row => row.Name != "Unapproved element" ), "An XHTML namespace prefix changed the allowed element name" );
        var foreign = result.Text.Replace( "<h:b>", "<h:b xmlns:h='urn:foreign'>", StringComparison.Ordinal );
        await reloaded.ReplaceDocumentSourceAsync( buffer.Path, foreign, ct: TestContext.Current.CancellationToken );
        Assert.True( Inspector.Inspect( reloaded, session.Project.Profile, cancellationToken: TestContext.Current.CancellationToken ).Any( row => row is { Name: "Unapproved element", Value: "<h:b>" } ), "A foreign namespace borrowed the XHTML profile permission" );
    }
}
