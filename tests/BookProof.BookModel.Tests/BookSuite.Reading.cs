using Xunit;

namespace Vipl.BookProof.BookModel.Tests;

public sealed partial class BookSuite
{
    // #463. A document that is a book by itself has no package that lists its parts.
    [ Fact( DisplayName = "A single document reads with other text and stays as it was" ) ]
    public async Task SingleDocumentReadsWithOtherText()
    {
        var token = TestContext.Current.CancellationToken;
        var book = await Html( "<p>Before</p>" );
        var document = Assert.Single( book.Documents );
        var source = document.Serialize();
        var other = source.Replace( "Before", "After", StringComparison.Ordinal );
        var reading = await book.ReadWithAsync( new Dictionary<string, string>
        {
            [ document.Path ] = other
        }, ct: token );
        Assert.Equal( other, Assert.Single( reading.Documents ).Serialize() );
        Assert.Equal( ( book.Name, book.IsEpub, source ), ( reading.Name, reading.IsEpub, book.GetDocumentSource( document.Path ) ) );
        Assert.Same( document, Assert.Single( ( await book.ReadWithAsync( new Dictionary<string, string>(), ct: token ) ).Documents ) );
    }
}
