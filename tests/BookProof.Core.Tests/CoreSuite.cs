using Xunit;

namespace Vipl.BookProof.Tests;

public sealed partial class CoreSuite : Vipl.BookProof.TestFixtures.DocumentFixtures
{
    private static Task<Book> LoadSourceSample( string name, CancellationToken token ) =>
        Book.LoadAsync( Path.Combine( AppContext.BaseDirectory, "Samples", name ), token );

    // #643. A document must stay editable without loading any session, workspace or validation provider.
    [ Fact ]
    public async Task StandaloneDocumentRoundTrip()
    {
        var token = TestContext.Current.CancellationToken;
        var book = await LoadSourceSample( "revision.epub", token );
        var original = book.GetDocumentSource( "book.xhtml" );
        var updated = original.Replace( "OCR error", "Independent edit", StringComparison.Ordinal );
        Assert.NotEqual( original, updated );
        await book.ReplaceDocumentSourceAsync( "book.xhtml", updated, ct: token );
        var bytes = await book.ExportBytesAsync( ct: token );
        var reopened = await Book.LoadBytesAsync( "edited.epub", bytes, ct: token );
        Assert.Contains( "Independent edit", reopened.GetDocumentSource( "book.xhtml" ), StringComparison.Ordinal );
    }

    // Introduced by 7230f37a "Centralize markup policies, error resources and theme geometry" (no issue cited): shared
    // markup policies keep distinct structural, Design projection and completion boundaries.
    [ Fact( DisplayName = "Shared markup policies retain distinct structural Design projection and completion boundaries" ) ]
    public void SharedMarkupPolicy()
    {
        Assert.True( HtmlGrammar.Paragraphs.SequenceEqual( new[]
        {
            "p", "h1", "h2", "h3", "h4", "h5", "h6"
        } ) );
        Assert.True( HtmlGrammar.Phrasing.Contains( HtmlTags.Anchor ) && !HtmlGrammar.EditableInline.Contains( HtmlTags.Anchor ) );
        Assert.True( HtmlGrammar.PhrasingParents.Contains( HtmlTags.Main ) && !HtmlGrammar.ProjectionBlocks.Contains( HtmlTags.Main ) );
        Assert.True( HtmlGrammar.ProjectionBlocks.Contains( HtmlTags.Div ) && !HtmlGrammar.DesignBlocks.Contains( HtmlTags.Div ) );
        Assert.True( HtmlGrammar.DesignBlocks.Contains( HtmlTags.TableCell ) && !HtmlGrammar.StyleBlocks.Contains( HtmlTags.TableCell ) );
        Assert.True( HtmlGrammar.ProjectionExcludedContainers.Contains( HtmlTags.Noscript )
            && !HtmlGrammar.DesignExcludedContainers.Contains( HtmlTags.Noscript ) );
        Assert.True( HtmlGrammar.CanCompleteChild( HtmlTags.TableRow, HtmlTags.TableCell )
            && !HtmlGrammar.CanCompleteChild( HtmlTags.TableRow, HtmlTags.Paragraph ) );
        Assert.True( HtmlGrammar.ResourceReferenceAttributes.SequenceEqual( new[] { "src", "href", "poster", "data" } ) );
        Assert.True( !HtmlGrammar.CanCompleteChild( HtmlTags.Anchor, HtmlTags.Anchor ) && HtmlGrammar.CanCompleteChild( HtmlTags.Anchor, HtmlTags.Emphasis ) );
        Assert.True( !HtmlGrammar.Phrasing.Contains( "SPAN" )
            && string.Equals( XmlNamespaces.Xhtml, "http://www.w3.org/1999/xhtml", StringComparison.Ordinal ) );
    }
}
