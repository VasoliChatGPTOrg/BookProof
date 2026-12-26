using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using AngleSharp;
using AngleSharp.Dom;
using AngleSharp.Html.Dom;
using AngleSharp.Html.Parser;
using AngleSharp.Text;

namespace Vipl.BookProof.BookModel;

/// <summary>
/// The DOM of a content document. The parser reads HTML, which has no empty-element tags, no CDATA sections and no internal DTD subset outside
/// foreign content: <c>&lt;a id="page1"/&gt;</c> would take in the text that follows and <c>&lt;script src="x.js"/&gt;</c> the rest of the file.
/// XHTML is therefore respelled for the parser, and every source reference leads to the text as it was written.
/// </summary>
public static partial class SourceDom
{
    private const string EmptyTagEnd = "/>";

    /// <summary>The start of a document that is XML: its declaration, or a root element in the XHTML namespace.</summary>
    [ GeneratedRegex( """\A\uFEFF?\s*<\?xml\s|<(?:[\w.-]+:)?html\b[^>]*["']http://www\.w3\.org/1999/xhtml["']""", RegexOptions.CultureInvariant ) ]
    private static partial Regex XhtmlDeclaration();

    /// <summary>What XHTML writes and HTML does not read, with the comments and instructions that may only look like it.</summary>
    [ GeneratedRegex( """
        <!--.*?-->|<\?.*?\?>
        |<!\[CDATA\[(?<cdata>.*?)\]\]>
        |(?<doctype><!DOCTYPE(?>(?:[^\[<>"']|"[^"]*"|'[^']*')*))\[(?>(?:[^\]"']|"[^"]*"|'[^']*')*)\]\s*(?=>)
        |<(?<raw>script|style)\b(?>(?:[^<>"'/]|/(?!>)|"[^"]*"|'[^']*')*)>(?<text>.*?)(?=</\k<raw>\s*>)
        |<(?<empty>[\w.:-]+)(?>(?:[^<>"'/]|/(?!>)|"[^"]*"|'[^']*')*)/>
        |(?<break></br\s*>)
        """, RegexOptions.CultureInvariant | RegexOptions.Singleline | RegexOptions.IgnorePatternWhitespace ) ]
    private static partial Regex XmlSpelling();

    [ GeneratedRegex( @"<!\[CDATA\[(?<cdata>.*?)\]\]>|(?<escaped>(?:(?!<!\[CDATA\[).)+)", RegexOptions.CultureInvariant | RegexOptions.Singleline ) ]
    private static partial Regex RawText();

    /// <summary>The respelled length in place of the source length at one position of the source.</summary>
    private readonly record struct Respelling( int Offset, int Length, int Written );

    private sealed record WrittenReference( TextPosition Position ) : ISourceReference;

    /// <summary>Parses the source of a content document; the source references of its elements are positions in <paramref name="source"/>.</summary>
    public static IHtmlDocument Parse( string source, IConfiguration? configuration = null )
    {
        var respellings = new List<Respelling>();
        var document = new HtmlParser( new HtmlParserOptions
        {
            IsKeepingSourceReferences = true
        }, BrowsingContext.New( configuration ) ).ParseDocument( Respell( source, respellings ) );
        if ( respellings.Count > 0 )
        {
            RestoreReferences( document, source, respellings );
        }
        return document;
    }

    /// <summary>The source as an HTML parser reads it with the elements and the text that XML gives it; HTML stays as it is.</summary>
    internal static string ForHtml( string source ) => Respell( source, [] );

    private static string Respell( string source, List<Respelling> respellings )
    {
        if ( !XhtmlDeclaration().IsMatch( source ) )
            return source;
        return XmlSpelling().Replace( source,
            match =>
        {
            if ( Written( match ) is not { } written )
                return match.Value;
            if ( written.Length != match.Length )
            {
                respellings.Add( new( match.Index, match.Length, written.Length ) );
            }
            return written;
        } );
    }

    private static string? Written( Match match )
    {
        if ( match.Groups[ "empty" ] is { Success: true, Value: var name } )
            return HtmlGrammar.VoidElements.Contains( name ) ? null : string.Concat( match.ValueSpan[ .. ^ EmptyTagEnd.Length ], $"></{name}>" );
        if ( match.Groups[ "cdata" ] is { Success: true, Value: var characters } )
            return XmlSyntax.EscapeText( characters );
        if ( match.Groups[ "text" ] is { Success: true, Value: var text } )
            return string.Concat( match.ValueSpan[ .. ^ text.Length ], Unescaped( text, match.Groups[ "raw" ].Value ) );
        if ( match.Groups[ "doctype" ] is { Success: true, Value: var declaration } )
            return declaration;
        return match.Groups[ "break" ].Success ? "" : null;
    }

    /// <summary>The characters of a script or style sheet, which HTML takes literally; text that would end the element stays escaped.</summary>
    private static string Unescaped( string text, string element )
    {
        var characters = RawText().Replace( text, match => match.Groups[ "cdata" ] is { Success: true, Value: var literal } ? literal : WebUtility.HtmlDecode( match.Value ) );
        return characters.Contains( "</" + element, StringComparison.OrdinalIgnoreCase ) ? text : characters;
    }

    private static void RestoreReferences( IDocument document, string source, List<Respelling> respellings )
    {
        var lines = SourceText.LineStarts( source );
        var next = 0;
        var shift = 0;
        // The parser may move elements away from their place, so the shifts are applied in the order of the text.
        foreach ( var element in document.All.OfType<Element>().Where( element => element.SourceReference?.Position.Index >= 0 ).OrderBy( element => element.SourceReference!.Position.Index ) )
        {
            var index = element.SourceReference!.Position.Index;
            while ( next < respellings.Count && respellings[ next ].Offset + shift + respellings[ next ].Written <= index )
            {
                shift += respellings[ next ].Written - respellings[ next ].Length;
                next ++;
            }

            var ( line, column ) = SourceText.CoordinatesAt( lines, index - shift );
            element.SourceReference = new WrittenReference( new( ( ushort ) line, ( ushort ) column, index - shift + 1 ) );
        }
    }
}
