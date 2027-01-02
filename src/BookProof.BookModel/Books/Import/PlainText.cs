using System.Text;
using System.Text.RegularExpressions;
using System.Xml;

namespace Vipl.BookProof.BookModel;

/// <summary>
/// Reads a plain text, such as the result of text recognition, as one XHTML document (#736). The file stays the source: a project keeps its bytes
/// as they are and derives the paragraphs from them each time it opens.
/// </summary>
internal static partial class PlainText
{
    private const char PageBreak = '\f';

    public static string ToXhtml( string title, string text )
    {
        var source = new StringBuilder( XmlSyntax.Utf8Declaration )
            .Append( $"<{HtmlTags.Html} {MarkupAttributes.Xmlns}=\"{XmlNamespaces.Xhtml}\">\n<{HtmlTags.Head}>\n<{HtmlTags.Title}>" )
            .Append( XmlSyntax.EscapeText( Readable( title ) ) )
            .Append( $"</{HtmlTags.Title}>\n</{HtmlTags.Head}>\n<{HtmlTags.Body}>\n" );
        foreach ( var paragraph in Paragraphs( text ) )
        {
            source.Append( $"<{HtmlTags.Paragraph}>" ).Append( XmlSyntax.EscapeText( Readable( paragraph ) ) ).Append( $"</{HtmlTags.Paragraph}>\n" );
        }

        return source.Append( $"</{HtmlTags.Body}>\n</{HtmlTags.Html}>\n" ).ToString();
    }

    /// <summary>
    /// Empty lines and page ends separate the paragraphs, whose lines are those of the printed page. A text without any empty line holds one
    /// paragraph in each line.
    /// </summary>
    private static IEnumerable<string> Paragraphs( string text )
    {
        string[] pages = [ .. text.Split( PageBreak ).Select( page => page.ReplaceLineEndings( "\n" ).Trim() ) ];
        var separated = pages.Any( page => EmptyLines().IsMatch( page ) );
        return pages
            .SelectMany( page => separated ? EmptyLines().Split( page ) : page.Split( '\n' ) )
            .Select( paragraph => string.Join( '\n', paragraph.Split( '\n' ).Select( line => line.Trim() ) ) )
            .Where( paragraph => paragraph.Length > 0 );
    }

    [ GeneratedRegex( """\n[^\S\n]*\n\s*""" ) ]
    private static partial Regex EmptyLines();

    /// <summary>The text without the control characters that XML cannot hold.</summary>
    private static string Readable( string text ) =>
        text.All( character => XmlConvert.IsXmlChar( character ) ) ? text : string.Concat( text.Where( character => char.IsSurrogate( character ) || XmlConvert.IsXmlChar( character ) ) );
}
