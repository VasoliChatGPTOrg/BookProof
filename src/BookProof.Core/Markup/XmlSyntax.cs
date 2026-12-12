using System.Text.RegularExpressions;

namespace Vipl.BookProof.Core.Markup;

/// <summary>Lexical XML markers shared by tolerant source scanners; parsers keep their own exact rules.</summary>
internal static partial class XmlSyntax
{
    internal const string StylesheetInstruction = "<?xml-stylesheet";
    internal const string CommentStart = "<!--";
    internal const string CommentEnd = "-->";
    internal const string CDataStart = "<![CDATA[";
    internal const string CDataEnd = "]]>";
    internal const string ProcessingInstructionStart = "<?";
    internal const string ProcessingInstructionEnd = "?>";
    internal const string DeclarationStart = "<!";
    internal const string Utf8Declaration = "<?xml version=\"1.0\" encoding=\"utf-8\"?>\n";

    internal static string NormalizeEncoding( string source ) => XmlEncodingValue().Replace( source, "${1}utf-8" );

    [ GeneratedRegex( """(\A\uFEFF?<\?xml\s+[^>]*\bencoding\s*=\s*['"])[^'"]+""", RegexOptions.IgnoreCase ) ]
    private static partial Regex XmlEncodingValue();

    internal static string EscapeText( string value ) => value
        .Replace( "&", "&amp;", StringComparison.Ordinal )
        .Replace( "<", "&lt;", StringComparison.Ordinal )
        .Replace( ">", "&gt;", StringComparison.Ordinal );

    internal static string EscapeAttribute( string value ) => EscapeText( value )
        .Replace( "\"", "&quot;", StringComparison.Ordinal )
        .Replace( "'", "&apos;", StringComparison.Ordinal );

    /// <summary>A value as it stands between quotes of the given kind: only what would end the value or start markup is escaped.</summary>
    internal static string EscapeQuoted( string value, char quote ) => value
        .Replace( "&", "&amp;", StringComparison.Ordinal )
        .Replace( "<", "&lt;", StringComparison.Ordinal )
        .Replace( quote.ToString(), quote == '"' ? "&quot;" : "&apos;", StringComparison.Ordinal );
}
