using Xunit;

namespace Vipl.BookProof.BlockEditing.Tests;

// #650 and #667. The original #351 cases and selection directions now run with the block editing engine.
public sealed partial class BlockEditingSuite
{
    [ Fact( DisplayName = "Contextual Design breaks preserve local XHTML structure and whitespace" ) ]
    public void PreservesBreakContext()
    {
        // Issue #351 (context decision matrix), introduced by 34e72858: Enter and Shift-Enter in headings, links, lists, quotes,
        // definition lists, table cells, containers, captions and pre keep the local XHTML structure and whitespace. Issue #500
        // (TD-53): its unchanged cases run through DesignBreakTest, which it shares with the selection test after it.
        DesignBreakTest(
            [
                ( "<h2 id='a'>|Text</h2>", false, "<p></p><h2 id='a'>Text</h2>" ),
                ( "<h2 id='a'>Text|</h2>", false, "<h2 id='a'>Text</h2><p></p>" ),
                ( "<h2 id='a'>Te|xt</h2>", false, "<h2 id='a'>Te</h2><h2 >xt</h2>" ),
                ( "<p><a href='#x'>Te|xt</a></p>", false, "<p><a href='#x'>Te</a></p><p><a href='#x'>xt</a></p>" ),
                ( "<p><a href='#x'>Text|</a> tail</p>", true, "<p><a href='#x'>Text</a><br/> tail</p>" ),
                ( "<ol><li>One|Two</li></ol>", false, "<ol><li>One</li><li>Two</li></ol>" ),
                ( "<ul><li><p>One|Two</p><ul><li>Nested</li></ul></li></ul>", false,
                "<ul><li><p>One</p></li><li><p>Two</p><ul><li>Nested</li></ul></li></ul>" ),
                ( "<ul><li>First</li><li>|</li></ul>", false, "<ul><li>First</li></ul><p></p>" ),
                ( "<blockquote><p>First</p><p>|</p></blockquote>", false, "<blockquote><p>First</p></blockquote><p></p>" ),
                ( "<dl><dt>Term|</dt></dl>", false, "<dl><dt>Term</dt><dd></dd></dl>" ),
                ( "<table><tbody><tr><td>A|B</td></tr></tbody></table>", false, "<table><tbody><tr><td><p>A</p><p>B</p></td></tr></tbody></table>" ),
                ( "<div>A|B</div>", false, "<div><p>A</p><p>B</p></div>" ),
                ( "<figure><figcaption>A|B</figcaption></figure>", false, "<figure><figcaption>A<br/>B</figcaption></figure>" ),
                ( "<pre> A|B</pre>", false, "<pre> A\nB</pre>" )
        ] );
    }

    [ Fact( DisplayName = "A Design break replaces a selection inside one block or across two blocks and leaves the caret after the break" ) ]
    public void ReplacesSelections()
    {
        // Issue #351: Enter and Shift-Enter first delete a selection, across blocks through the range edit of #348, and then
        // break at the caret that remains. Issue #500 (TD-53): the break reads the source again after each deletion in a loop
        // instead of calling itself; this pins a selection inside one block and one across two blocks, in both directions, to
        // the results of the recursive version.
        DesignBreakTest(
            [
                ( "<p id='a'>Alpha [Beta ]Gamma</p>", false, "<p id='a'>Alpha </p><p >Gamma</p>" ),
                ( "<p id='a'>Alpha [Beta] Gamma</p>", true, "<p id='a'>Alpha <br/> Gamma</p>" ),
                ( "<p id='a'>One [two</p><p id='b'>three] four</p>", false, "<p id='a'>One </p><p ><span id='b'></span> four</p>" )
        ] );
    }

    /// <summary>
    /// Wraps each fragment in an XHTML document, breaks the document at the marks of the fragment and
    /// checks the broken source and a collapsed caret before its end. A '|' marks a caret; '[' and ']' mark a selection, which
    /// is broken from each end. Issue #500 (TD-53): it owns the checks that the contextual and the selection break tests repeated.
    /// </summary>
    private static void DesignBreakTest( ( string Fragment, bool Soft, string Expected )[] cases )
    {
        const string begin = "<html xmlns='http://www.w3.org/1999/xhtml'><head><title>Contexts</title></head><body>";
        const string finish = "</body></html>";
        foreach ( var ( fragment, soft, expected ) in cases )
        {
            var ( clean, start, end ) = WithoutBreakMarks( begin + fragment + finish );
            ( int Anchor, int Active )[] directions = start == end ? [ ( start, end ) ] : [ ( start, end ), ( end, start ) ];
            foreach ( var ( anchor, active ) in directions )
            {
                var result = SourceParagraphKeys.Break( clean, anchor, active, soft, ct: TestContext.Current.CancellationToken );
                Assert.Equal( begin + expected + finish, result.Text );
                Assert.True( result.Anchor == result.Active && result.Active < result.Text.Length, result.Text );
            }
        }
    }

    /// <summary>Removes the caret mark '|', or the selection marks '[' and ']', and returns the text with the marked range.</summary>
    private static ( string Text, int Start, int End ) WithoutBreakMarks( string marked )
    {
        var caret = marked.IndexOf( '|' );
        if ( caret >= 0 )
        {
            return ( marked.Remove( caret, 1 ), caret, caret );
        }

        var open = marked.IndexOf( '[' );
        var close = marked.IndexOf( ']' );
        return ( marked.Remove( close, 1 ).Remove( open, 1 ), open, close - 1 );
    }
}
