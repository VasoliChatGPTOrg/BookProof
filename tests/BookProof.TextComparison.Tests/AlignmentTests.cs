using Vipl.BookProof.BookModel;
using Vipl.BookProof.Projection;
using Xunit;

namespace Vipl.BookProof.TextComparison.Tests;

public sealed class AlignmentTests
{
    // #643, #671. The reader can align a book pair without installing any review or editing commands.
    [ Fact ]
    public async Task CompareWithoutEditingSession()
    {
        var token = TestContext.Current.CancellationToken;
        var original = await Book.LoadBytesAsync( "before.html", "<p>One two three</p>"u8.ToArray(), ct: token );
        var revision = await Book.LoadBytesAsync( "after.html", "<p>One new three</p>"u8.ToArray(), ct: token );
        var comparison = ComparisonEngine.Compare( original, revision, new CompareOptions(), token );
        var change = Assert.Single( comparison.Changes );
        Assert.Equal( "two", change.BeforeText.Trim() );
        Assert.Equal( "new", change.AfterText.Trim() );
        Assert.NotEmpty( comparison.Matches );
    }
}
