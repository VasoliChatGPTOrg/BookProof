using Xunit;

namespace Vipl.BookProof.BookModel.Tests;

public sealed partial class BookSuite : Vipl.BookProof.TestFixtures.DocumentFixtures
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

    // #643. Design caret mapping needs the same bounded source units as document decoding.
    [ Theory ]
    [ InlineData( "x&amp;", 6, 5, 1 ) ]
    [ InlineData( "x&amp;", 5, 1, 1 ) ]
    [ InlineData( "x&#x1F600;", 10, 9, 2 ) ]
    [ InlineData( "x\r\n", 3, 2, 1 ) ]
    [ InlineData( "x\r\n", 2, 1, 1 ) ]
    public void BoundedTextUnit( string source, int end, int length, int characters )
    {
        Assert.Equal( ( length, characters ), SourceText.TextUnitAt( source, 1, end ) );
    }
}
