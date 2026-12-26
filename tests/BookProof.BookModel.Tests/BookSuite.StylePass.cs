using AngleSharp.Css.Dom;
using Xunit;

namespace Vipl.BookProof.BookModel.Tests;

public sealed partial class BookSuite
{
    // Issue #62: a large book opened slowly because each paragraph's style looked through the whole chapter again. A pass that reads the style
    // sheets once must give every element the style it had, with inheritance, relative lengths, order, importance and hidden text.
    [ Theory( DisplayName = "One pass over a chapter gives every element the computed style it has on its own" ) ]
    [ InlineData( "p { color: red } .quote p { color: blue !important; margin: 1em 2% } p:nth-child(2) { color: green; font-size: 1.5em }" ) ]
    [ InlineData( "body { font-size: 20px; line-height: 1.4 } div { font-size: 80%; text-indent: 2em } p { font-size: larger; width: 50vw; height: 90vh }" ) ]
    [ InlineData( ".gone { display: none } .quote { visibility: hidden } em { visibility: visible; font-weight: bolder } * { color: inherit }" ) ]
    [ InlineData( "@media print { p { display: none } } @media screen { p { text-align: center } } :root { --ink: #123 } p { color: var(--ink); width: calc(100% - 2em) }" ) ]
    [ InlineData( "p { font: italic bold 12px/30px Georgia, serif } div > p + p { all: initial } p::first-line { color: red } p { margin: 1zz }" ) ]
    [ InlineData( "" ) ]
    public void StylesOfOnePass( string css )
    {
        using var document = SourceDom.Parse( "<html xmlns=\"http://www.w3.org/1999/xhtml\"><head><title>t</title><style>" + css + "</style><style>em { color: teal }</style></head><body dir=\"ltr\">" +
            "<div class=\"quote\"><p>One <em>two <b style=\"font-size: 2em; color: olive\">three</b></em></p><p align=\"right\">Four</p><p style=\"margin: 3em\">Five</p></div>" +
            "<p class=\"gone\">Six <em>seven</em></p><table width=\"50%\"><tr><td bgcolor=\"#ff0000\">Eight</td></tr></table><ul><li>Nine<ul><li>Ten</li></ul></li></ul></body></html>", CssEnvironment.Configuration );
        StylePass styles = new();
        // The last element comes first, so that a pass does not depend on having met the ancestors.
        foreach ( var element in document.All.Reverse() )
        {
            Assert.Equal( Values( CssEnvironment.ComputedStyle( element ) ), Values( styles.ComputedStyle( element ) ) );
        }

        return;

        static string? Values( ICssStyleDeclaration? style ) => style is null ? null : string.Join( '\n', style.Select( property => property.Name + ": " + property.Value ) );
    }
}
