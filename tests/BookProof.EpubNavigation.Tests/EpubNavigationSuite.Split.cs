using Vipl.BookProof.Core;
using Xunit;

namespace Vipl.BookProof.EpubNavigation.Tests;

// #679 and #667: the CoreSuite section break case uses the EPUB split operation and the original assertions.
public sealed partial class EpubNavigationSuite
{
    [ Fact( DisplayName = "A section break splits a spine document between top-level blocks, places the new document after it and repoints moved targets and backlinks" ) ]
    public async Task SplitsSpineDocument()
    {
        var book = await ChapterBook( ( "one.xhtml", "<p id='r'>Text<a id='ref1' href='#n1'>1</a></p><p id='second'>Second part.</p><aside id='n1'><a href='#ref1'>back</a> Note.</aside>" ), ( "two.xhtml", "<p><a href='one.xhtml#second'>Jump</a> and <a href='one.xhtml#r'>stay</a></p>" ) );
        var session = new EditingSession( new ReviewProject
        {
            After = book
        } );
        var source = book.GetDocumentSource( "one.xhtml" );
        var inside = source.IndexOf( "Second", StringComparison.Ordinal ) + 3;
        var refused = false;
        try
        {
            await session.SplitDocumentAsync( "one.xhtml", source, inside, "one-2.xhtml", ct: TestContext.Current.CancellationToken );
        }
        catch ( InvalidDataException )
        {
            refused = true;
        }

        Assert.True( refused && session.Project.After!.GetDocumentSource( "one.xhtml" ) == source && !session.CanUndo, "A split inside paragraph text was not refused" );
        var boundary = source.IndexOf( "<p id='second'>", StringComparison.Ordinal );
        var created = await session.SplitDocumentAsync( "one.xhtml", source, boundary, "one-2.xhtml", ct: TestContext.Current.CancellationToken );
        book = session.Project.After!;
        var first = book.GetDocumentSource( "one.xhtml" );
        var second = book.GetDocumentSource( created );
        Assert.True( created == "one-2.xhtml" && book.Documents.Select( document => document.Path ).SequenceEqual( [ "one.xhtml", "one-2.xhtml", "two.xhtml" ] ),
            "The new document was not placed after the split one: " + string.Join( ", ", book.Documents.Select( document => document.Path ) ) );
        Assert.True( first.Contains( "href='one-2.xhtml#n1'", StringComparison.Ordinal ) && !first.Contains( "Second part", StringComparison.Ordinal ) && second.Contains( "href='one.xhtml#ref1'", StringComparison.Ordinal ) && second.Contains( "Second part", StringComparison.Ordinal ) && !second.Contains( "id='r'", StringComparison.Ordinal ),
            $"The halves or their note links were wrong: {first} / {second}" );
        var other = book.GetDocumentSource( "two.xhtml" );
        Assert.True( other.Contains( "href='one-2.xhtml#second'", StringComparison.Ordinal ) && other.Contains( "href='one.xhtml#r'", StringComparison.Ordinal ), "A link to a moved ID was not repointed: " + other );
    }
}
