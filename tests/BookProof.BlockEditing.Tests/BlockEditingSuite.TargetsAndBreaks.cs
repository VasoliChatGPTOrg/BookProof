using Vipl.BookProof.Core;

namespace Vipl.BookProof.BlockEditing.Tests;

internal sealed partial class BlockEditingSuite
{
    // #650, #678. Preserve the thematic break and anchor scenarios from CoreSuite.StyleUsageChecks with their XHTML editor.
    private async Task TargetsAndBreaks()
    {
        // Issue #268: Insert offers a thematic break at a block boundary; this protects splitting paragraph text with
        // attributes and IDs kept on one side and the refusal inside headings, lists and inline formatting.
        await Test( "A thematic break splits paragraph text keeping attributes and IDs on one side, goes between blocks and refuses headings, lists and inline formatting",
            () =>
            {
                const string head = "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Breaks</title></head><body>";
                const string source = head + "<p id='first' class='prose'>Before break after.</p><h1>Title</h1><ul><li>Item</li></ul><p>A <em>marked</em> word.</p></body></html>";
                var caret = source.IndexOf( " after", StringComparison.Ordinal );
                var split = SourceBreaks.InsertThematicBreak( source, caret, caret );
                Check( split.Text.Contains( "<p id='first' class='prose'>Before break</p><hr/><p class='prose'> after.</p>", StringComparison.Ordinal ) && split.Text[ split.Active .. ].StartsWith( "<p class='prose'> after", StringComparison.Ordinal ),
                    "The paragraph was not split around the break: " + split.Text );
                var start = source.IndexOf( "Before", StringComparison.Ordinal );
                Check( SourceBreaks.InsertThematicBreak( source, start, start ).Text.Contains( "<hr/><p id='first'", StringComparison.Ordinal ), "A caret at the paragraph start did not put the break before it" );
                var between = source.IndexOf( "<h1>", StringComparison.Ordinal );
                Check( SourceBreaks.InsertThematicBreak( source, between, between ).Text.Contains( "</p><hr/><h1>", StringComparison.Ordinal ), "A caret between blocks did not insert the break there" );
                foreach ( var refused in new[]
                         {
                             source.IndexOf( "Title", StringComparison.Ordinal ) + 2, source.IndexOf( "Item", StringComparison.Ordinal ) + 2, source.IndexOf( "marked", StringComparison.Ordinal ) + 2
                         } )
                {
                    var threw = false;
                    try
                    {
                        SourceBreaks.InsertThematicBreak( source, refused, refused );
                    }
                    catch ( InvalidDataException )
                    {
                        threw = true;
                    }

                    Check( threw, "A thematic break was inserted in a prohibited container at " + refused );
                }

                return Task.CompletedTask;
            } );

        await Test( "An anchor inserts an empty target with a unique ID at the caret, keeps existing IDs and becomes a link picker target",
            async () =>
            {
                var book = await ChapterBook( ( "one.xhtml", "<p id='first'>Before after.</p><ul><li id='item'>Item</li></ul>" ) );
                var source = book.GetDocumentSource( "one.xhtml" );
                var caret = source.IndexOf( " after", StringComparison.Ordinal );
                Check( SourceAnchors.UsedIds( source ).SetEquals( [ "first", "item" ] ), "The used IDs were not read" );
                var inserted = SourceAnchors.Insert( source, caret, caret, "mark" );
                Check( inserted.Text.Contains( "<p id='first'>Before<span id=\"mark\"></span> after.</p>", StringComparison.Ordinal ), "The anchor was not inserted at the caret: " + inserted.Text );
                foreach ( var ( id, offset ) in new[]
                         {
                             ( "first", caret ), ( "1bad", caret ), ( "mark", source.IndexOf( "<ul>", StringComparison.Ordinal ) )
                         } )
                {
                    var refused = false;
                    try
                    {
                        SourceAnchors.Insert( source, offset, offset, id );
                    }
                    catch ( InvalidDataException )
                    {
                        refused = true;
                    }

                    Check( refused, $"The anchor {id} at {offset} was not refused" );
                }

                await book.ReplaceDocumentSourceAsync( "one.xhtml", inserted.Text );
                var targets = LinkTargets.Capture( new EditingSession( new ReviewProject
                {
                    After = book
                } ) );
                Check( targets.Suggestions( "one.xhtml" ).Contains( "#mark" ), "The link picker did not offer the anchor" );
            } );
    }
}
