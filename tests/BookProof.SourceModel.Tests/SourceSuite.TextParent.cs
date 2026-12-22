using Vipl.BookProof.BookModel;
using Xunit;

namespace Vipl.BookProof.SourceModel.Tests;

public sealed partial class SourceSuite
{
    // Found with #646. What is inserted at the caret (images f3a1882a9, notes caf1dd504, page markers c65b15d99, characters #239) was
    // refused directly before an inline element, such as emphasis or the line break that ends a verse. A place between two blocks or
    // inside a tag is in no text and stays refused.
    [ Theory( DisplayName = "A place directly before an inline element belongs to the text in front of it" ) ]
    [ InlineData( "<p>Alpha |<em>beta</em></p>", "p" ) ]
    [ InlineData( "<p>Alpha|<br/>beta</p>", "p" ) ]
    [ InlineData( "<p>|<strong><em>beta</em></strong></p>", "p" ) ]
    [ InlineData( "<p><strong>|<em>beta</em></strong></p>", "strong" ) ]
    [ InlineData( "<p>Alpha <em>|beta</em></p>", "em" ) ]
    [ InlineData( "<p>Alpha <em>beta|</em></p>", "em" ) ]
    [ InlineData( "<p>Alpha <em>beta</em>|</p>", "p" ) ]
    [ InlineData( "<p>Alpha |<em>beta</em>|</p>", "p" ) ]
    [ InlineData( "<p>Alpha <em>|beta|</em></p>", "em" ) ]
    [ InlineData( "<p>Alpha <|em>beta</em></p>", null ) ]
    [ InlineData( "<p>Alpha <em>beta</|em></p>", null ) ]
    [ InlineData( "<p>Alpha</p>|<p>beta</p>", null ) ]
    [ InlineData( "<p>Alpha</p>|<ul><li>beta</li></ul>", null ) ]
    public void TextBeforeInlineElement( string marked, string? expected )
    {
        var parts = XhtmlSource( marked ).Split( '|' );
        var start = parts[ 0 ].Length;
        var end = parts.Length == 3 ? start + parts[ 1 ].Length : start;
        SourceElement[] elements = [ .. SourceXml.Read( string.Concat( parts ), TestContext.Current.CancellationToken ) ];
        Assert.Equal( expected, SourceStructure.TextParent( elements, start, end )?.Local );
    }
}
