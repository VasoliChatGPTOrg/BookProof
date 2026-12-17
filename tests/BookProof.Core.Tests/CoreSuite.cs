using Vipl.BookProof.TestFixtures;
using Xunit;

namespace Vipl.BookProof.Tests;

public sealed partial class CoreSuite : BookFixtureSuite
{
    private static readonly string SamplesDirectory = Path.GetFullPath( Path.Combine( AppContext.BaseDirectory, "../../../../../samples" ) );

    private static Task<Book> Sample( string name ) => Book.LoadAsync( Path.Combine( SamplesDirectory, name ), TestContext.Current.CancellationToken );

    // #667. The optional real-book round trip from the Core console runner uses a private local EPUB.
    [ Fact( DisplayName = "Real Kant EPUB: 80 note references, 80 bodies, 393 page markers; lossless no-edit export" ) ]
    public async Task RealBookRoundTrip()
    {
        var path = Environment.GetEnvironmentVariable( "BOOKPROOF_KANT_EPUB" );
        Assert.SkipWhen( string.IsNullOrWhiteSpace( path ), "Set BOOKPROOF_KANT_EPUB to run the private book fixture." );
        var book = await Book.LoadAsync( path, TestContext.Current.CancellationToken );
        var inspection = Inspector.Inspect( book, new ValidationProfile(), cancellationToken: TestContext.Current.CancellationToken );
        Assert.Equal( 80, inspection.Count( item => item.Category == "Footnotes" ) );
        Assert.Equal( 393, inspection.Count( item => item.Category == "Pages" ) );
        Assert.DoesNotContain( inspection, item => item.Name == "Broken footnote reference" );
        Assert.Empty( ComparisonEngine.Compare( book, book, new CompareOptions( Scope: TextScope.All ), ct: TestContext.Current.CancellationToken ).Changes );
        var bytes = await book.ExportBytesAsync( ct: TestContext.Current.CancellationToken );
        var reload = await Book.LoadBytesAsync( "roundtrip.epub", bytes, ct: TestContext.Current.CancellationToken );
        Assert.All( book.Resources, resource => Assert.Equal( resource.Value, reload.Resources[ resource.Key ] ) );
    }
}
