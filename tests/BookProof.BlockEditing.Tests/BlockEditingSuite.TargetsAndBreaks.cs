using Vipl.BookProof.Core;
using Xunit;

namespace Vipl.BookProof.BlockEditing.Tests;

// #650, #678. Preserve the thematic break and anchor scenarios from CoreSuite.StyleUsageChecks with their XHTML editor.
public sealed partial class BlockEditingSuite
{
    // Issue #268: Insert offers a thematic break at a block boundary; this protects splitting paragraph text with
    // attributes and IDs kept on one side and the refusal inside headings, lists and inline formatting.
    [ Fact( DisplayName = "A thematic break splits paragraph text keeping attributes and IDs on one side, goes between blocks and refuses headings, lists and inline formatting" ) ]
    public void SplitsThematicBreak()
    {
        const string head = "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Breaks</title></head><body>";
        const string source = head + "<p id='first' class='prose'>Before break after.</p><h1>Title</h1><ul><li>Item</li></ul><p>A <em>marked</em> word.</p></body></html>";
        var caret = source.IndexOf( " after", StringComparison.Ordinal );
        var split = SourceBreaks.InsertThematicBreak( source, caret, caret, ct: TestContext.Current.CancellationToken );
        Assert.True( split.Text.Contains( "<p id='first' class='prose'>Before break</p><hr/><p class='prose'> after.</p>", StringComparison.Ordinal ) && split.Text[ split.Active .. ].StartsWith( "<p class='prose'> after", StringComparison.Ordinal ), "The paragraph was not split around the break: " + split.Text );
        var start = source.IndexOf( "Before", StringComparison.Ordinal );
        Assert.True( SourceBreaks.InsertThematicBreak( source, start, start, ct: TestContext.Current.CancellationToken ).Text.Contains( "<hr/><p id='first'", StringComparison.Ordinal ), "A caret at the paragraph start did not put the break before it" );
        var between = source.IndexOf( "<h1>", StringComparison.Ordinal );
        Assert.True( SourceBreaks.InsertThematicBreak( source, between, between, ct: TestContext.Current.CancellationToken ).Text.Contains( "</p><hr/><h1>", StringComparison.Ordinal ), "A caret between blocks did not insert the break there" );
        foreach ( var refused in new[]
        {
            source.IndexOf( "Title", StringComparison.Ordinal ) + 2,
            source.IndexOf( "Item", StringComparison.Ordinal ) + 2,
            source.IndexOf( "marked", StringComparison.Ordinal ) + 2
        }

        )
        {
            var threw = false;
            try
            {
                SourceBreaks.InsertThematicBreak( source, refused, refused, ct: TestContext.Current.CancellationToken );
            }
            catch ( InvalidDataException )
            {
                threw = true;
            }

            Assert.True( threw, "A thematic break was inserted in a prohibited container at " + refused );
        }
    }

    [ Fact( DisplayName = "An anchor inserts an empty target with a unique ID at the caret, keeps existing IDs and becomes a link picker target" ) ]
    public async Task InsertsUniqueAnchor()
    {
        var book = await ChapterBook( ( "one.xhtml", "<p id='first'>Before after.</p><ul><li id='item'>Item</li></ul>" ) );
        var source = book.GetDocumentSource( "one.xhtml" );
        var caret = source.IndexOf( " after", StringComparison.Ordinal );
        Assert.True( SourceAnchors.UsedIds( source, ct: TestContext.Current.CancellationToken ).SetEquals( [ "first", "item" ] ), "The used IDs were not read" );
        var inserted = SourceAnchors.Insert( source, caret, caret, "mark", ct: TestContext.Current.CancellationToken );
        Assert.True( inserted.Text.Contains( "<p id='first'>Before<span id=\"mark\"></span> after.</p>", StringComparison.Ordinal ), "The anchor was not inserted at the caret: " + inserted.Text );
        foreach ( var ( id, offset ) in new[]
        {
            ( "first", caret ),
            ( "1bad", caret ),
            ( "mark", source.IndexOf( "<ul>", StringComparison.Ordinal ) )
        }

        )
        {
            var refused = false;
            try
            {
                SourceAnchors.Insert( source, offset, offset, id, ct: TestContext.Current.CancellationToken );
            }
            catch ( InvalidDataException )
            {
                refused = true;
            }

            Assert.True( refused, $"The anchor {id} at {offset} was not refused" );
        }

        await book.ReplaceDocumentSourceAsync( "one.xhtml", inserted.Text, ct: TestContext.Current.CancellationToken );
        var targets = LinkTargets.Capture( new EditingSession( new ReviewProject
        {
            After = book
        } ) );
        Assert.True( targets.Suggestions( "one.xhtml", ct: TestContext.Current.CancellationToken ).Contains( "#mark" ), "The link picker did not offer the anchor" );
    }
}
