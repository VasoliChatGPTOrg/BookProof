using System.Diagnostics;
using System.Text.RegularExpressions;
using System.Xml;
using Xunit;

namespace Vipl.BookProof.BookModel.Tests;

// #690 (EPUB 2 named entities, approved for the shared reader in #675 comment 7901173018), #453.
// EPUB 2 XHTML declares the XHTML 1.1 DTD and uses HTML names such as &nbsp;. The shared reader must
// accept the names HTML defines without processing the document's DTD or resolving anything external,
// keep source offsets and line breaks exact, and keep refusing unknown, document-defined and external
// entities and entity expansion.
public sealed partial class BookSuite
{
    private const string Epub2DocumentType = "<!DOCTYPE html PUBLIC \"-//W3C//DTD XHTML 1.1//EN\"\r\n  \"http://www.w3.org/TR/xhtml11/DTD/xhtml11.dtd\">";

    private static string Epub2Xhtml( string body, string documentType = Epub2DocumentType ) =>
        "<?xml version=\"1.0\" encoding=\"utf-8\"?>\r\n" + documentType + "\r\n<html xmlns=\"http://www.w3.org/1999/xhtml\"><head><title>t</title></head>\r\n<body>" + body + "</body></html>";

    private static List<( XmlNodeType, string, string )> Events( XmlReader reader )
    {
        using var owned = reader;
        List<( XmlNodeType, string, string )> events = [];
        while ( owned.Read() )
        {
            events.Add( ( owned.NodeType, owned.Name, owned.Value ) );
        }
        return events;
    }

    private static XDocument Load( string source )
    {
        using var reader = SourceText.ReadXml( source );
        return XDocument.Load( reader, LoadOptions.PreserveWhitespace | LoadOptions.SetLineInfo );
    }

    // #690: well-formed XML without HTML names reads exactly as before, including its DOCTYPE node.
    [ Fact ]
    public void NamedEntitiesLeaveOrdinaryXmlUnchanged()
    {
        var source = Epub2Xhtml( "<p>a &amp; b &#160;c</p>" );
        using var plain = XmlReader.Create( new StringReader( source ), new()
        {
            DtdProcessing = DtdProcessing.Ignore,
            XmlResolver = null
        } );
        Assert.Equal( Events( plain ), Events( SourceText.ReadXml( source ) ) );
        Assert.Equal( "a & b \u00A0c", Load( source ).Descendants().Single( element => element.Name.LocalName == "p" ).Value );
        SourceText.ValidateXhtml( source );
    }

    // #690: EPUB 2 XHTML with HTML names, including a two-code-point name, reads with the decoded characters.
    [ Fact ]
    public void NamedEntitiesReadEpub2Xhtml()
    {
        var source = Epub2Xhtml( "<p>a&nbsp;b&mdash;c&eacute;&NotEqualTilde;&amp;</p>" );
        SourceText.ValidateXhtml( source );
        var paragraph = Load( source ).Descendants().Single( element => element.Name.LocalName == "p" );
        Assert.Equal( "a\u00A0b\u2014c\u00E9\u2242\u0338&", paragraph.Value );
    }

    // #690: offsets, line/column positions and line breaks after the blanked DOCTYPE stay those of the source.
    [ Fact ]
    public void NamedEntitiesKeepSourceCoordinates()
    {
        var source = Epub2Xhtml( "<p>a&nbsp;b</p>\r\n<p id=\"second\">c</p>" );
        var starts = SourceText.LineStarts( source, TestContext.Current.CancellationToken );
        var openings = Regex.Matches( source, "<(?=[a-z])" ).Select( opening => SourceText.CoordinatesAt( starts, opening.Index ) );
        var elements = Load( source ).Descendants().Select( element => ( ( ( IXmlLineInfo ) element ).LineNumber, ( ( IXmlLineInfo ) element ).LinePosition - 1 ) );
        Assert.Equal( openings, elements );
        Assert.Equal( 6, starts.Length );
    }

    // #690: unknown names and names the document declares itself stay refused, external entities stay unresolved and nested
    // expansion stays impossible, with or without HTML names: the document's DTD is never processed, so each refusal names the
    // reference it could not resolve and comes at once.
    [ Theory ]
    [ InlineData( "", "<p>&notanentity;</p>", "notanentity" ) ]
    [ InlineData( "", "<p>&nbsp;&notanentity;</p>", "notanentity" ) ]
    [ InlineData( "<!DOCTYPE html [ <!ENTITY own \"x\"> ]>", "<p>&own;</p>", "own" ) ]
    [ InlineData( "<!DOCTYPE html [ <!-- ] > --> <!ENTITY own 'x]>'> ]>", "<p>&nbsp;&own;</p>", "own" ) ]
    [ InlineData( "<!DOCTYPE html [ <!ENTITY xxe SYSTEM \"file:///etc/passwd\"> ]>", "<p>&xxe;</p>", "xxe" ) ]
    [ InlineData( "<!DOCTYPE html [ <!ENTITY xxe SYSTEM \"file:///etc/passwd\"> ]>", "<p>&nbsp;&xxe;</p>", "xxe" ) ]
    [ InlineData( "<!DOCTYPE html [ <!ENTITY a \"aaaaaaaaaa\"> <!ENTITY b \"&a;&a;&a;&a;&a;&a;&a;&a;&a;&a;\"> <!ENTITY c \"&b;&b;&b;&b;&b;&b;&b;&b;&b;&b;\"> <!ENTITY d \"&c;&c;&c;&c;&c;&c;&c;&c;&c;&c;\"> <!ENTITY e \"&d;&d;&d;&d;&d;&d;&d;&d;&d;&d;\"> <!ENTITY f \"&e;&e;&e;&e;&e;&e;&e;&e;&e;&e;\"> <!ENTITY g \"&f;&f;&f;&f;&f;&f;&f;&f;&f;&f;\"> <!ENTITY h \"&g;&g;&g;&g;&g;&g;&g;&g;&g;&g;\"> ]>", "<p>&nbsp;&h;</p>", "h" ) ]
    [ InlineData( "<!DOCTYPE html SYSTEM \"http://127.0.0.1:1/never.dtd\">", "<p>&nbsp;&ext;</p>", "ext" ) ]
    public void NamedEntitiesRefuseUnsafeReferences( string documentType, string body, string unresolved )
    {
        var source = Epub2Xhtml( body, documentType );
        var watch = Stopwatch.StartNew();
        var refused = Assert.Throws<XmlException>( () => Load( source ) );
        Assert.Contains( $"'{unresolved}'", refused.Message, StringComparison.Ordinal );
        Assert.True( watch.Elapsed < TimeSpan.FromSeconds( 5 ), $"Refusal took {watch.Elapsed}." );
    }
}
