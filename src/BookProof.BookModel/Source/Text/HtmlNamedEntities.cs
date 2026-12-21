using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using AngleSharp.Html;

namespace Vipl.BookProof.BookModel;

/// <summary>
/// Reads EPUB 2 XHTML that uses HTML named character references such as <c>&amp;nbsp;</c> (#690, #453).
/// The document's own DOCTYPE is never processed: it is blanked with spaces of the same length, keeping
/// line breaks, so every source offset and line/column stays the same. Only the names the document uses
/// and the HTML decoder of the source model knows are declared, each as a character reference; unknown
/// and document-defined entities remain undeclared and are refused by the XML reader as before.
/// </summary>
internal static partial class HtmlNamedEntities
{
    private const string DocumentTypeOpening = "<!DOCTYPE";
    private const string RootDocumentType = "html";

    private static readonly HashSet<string> PredefinedXmlEntities = [ with( StringComparer.Ordinal ), "amp", "lt", "gt", "quot", "apos" ];

    internal static XmlReader Read( string source, XmlReaderSettings settings )
    {
        var declarations = Declarations( source );
        if ( declarations.Length == 0 )
        {
            return XmlReader.Create( new StringReader( source ), settings );
        }

        var parsing = settings.Clone();
        parsing.DtdProcessing = DtdProcessing.Parse;
        parsing.XmlResolver = null;
        // Every declared entity is one character reference, so no expansion can exceed the source itself.
        parsing.MaxCharactersFromEntities = Math.Max( source.Length, 1 );
        var context = new XmlParserContext( null, null, RootDocumentType, null, null, declarations, null, null, XmlSpace.None );
        return XmlReader.Create( new StringReader( WithoutDocumentType( source ) ), parsing, context );
    }

    /// <summary>Internal subset that declares the used HTML names, or empty when the document needs none.</summary>
    internal static string Declarations( string source )
    {
        if ( !source.Contains( '&' ) )
        {
            return "";
        }

        var declarations = new StringBuilder();
        HashSet<string> declared = new( StringComparer.Ordinal );
        foreach ( Match reference in NamedReference().Matches( source ) )
        {
            var name = reference.Groups[ 1 ].Value;
            if ( PredefinedXmlEntities.Contains( name ) || !declared.Add( name ) )
            {
                continue;
            }

            if ( HtmlEntityProvider.Resolver.GetSymbol( name + ";" ) is not { Length: > 0 } symbol )
            {
                continue;
            }

            declarations.Append( "<!ENTITY " ).Append( name ).Append( " \"" );
            for ( var index = 0; index < symbol.Length; index += char.IsSurrogatePair( symbol, index ) ? 2 : 1 )
            {
                declarations.Append( "&#x" ).Append( char.ConvertToUtf32( symbol, index ).ToString( "X", CultureInfo.InvariantCulture ) ).Append( ';' );
            }
            declarations.Append( "\">" );
        }
        return declarations.ToString();
    }

    /// <summary>The source with its prolog DOCTYPE replaced by spaces of the same length, keeping line breaks.</summary>
    internal static string WithoutDocumentType( string source )
    {
        var start = DocumentTypeStart( source );
        if ( start < 0 )
        {
            return source;
        }

        var end = DocumentTypeEnd( source, start + DocumentTypeOpening.Length );
        if ( end < 0 )
        {
            return source;
        }

        return string.Create( source.Length,
            ( source, start, end ),
            static ( target, state ) =>
        {
            state.source.AsSpan().CopyTo( target );
            for ( var index = state.start; index < state.end; index ++ )
            {
                if ( target[ index ] is not ( '\r' or '\n' ) )
                {
                    target[ index ] = ' ';
                }
            }
        } );
    }

    private static int DocumentTypeStart( string source )
    {
        var index = 0;
        while ( index < source.Length )
        {
            if ( char.IsWhiteSpace( source[ index ] ) || source[ index ] == '\uFEFF' )
            {
                index ++;
                continue;
            }

            if ( source.AsSpan( index ).StartsWith( DocumentTypeOpening, StringComparison.Ordinal ) )
                return index;
            var close = source.AsSpan( index ).StartsWith( "<?", StringComparison.Ordinal ) ? "?>"
                : source.AsSpan( index ).StartsWith( "<!--", StringComparison.Ordinal ) ? "-->" : null;
            if ( close is null )
                return - 1;
            var end = source.IndexOf( close, index + 2, StringComparison.Ordinal );
            if ( end < 0 )
                return - 1;
            index = end + close.Length;
        }
        return - 1;
    }

    private static int DocumentTypeEnd( string source, int index )
    {
        var internalSubset = false;
        while ( index < source.Length )
        {
            switch ( source[ index ] )
            {
                case '"' or '\'':
                    index = source.IndexOf( source[ index ], index + 1 );
                    if ( index < 0 )
                        return - 1;
                    break;
                case '<' when internalSubset && source.AsSpan( index ).StartsWith( "<!--", StringComparison.Ordinal ):
                    index = source.IndexOf( "-->", index + 4, StringComparison.Ordinal );
                    if ( index < 0 )
                        return - 1;
                    index += 2;
                    break;
                case '[':
                    internalSubset = true;
                    break;
                case ']':
                    internalSubset = false;
                    break;
                case '>' when !internalSubset:
                    return index + 1;
            }
            index ++;
        }
        return - 1;
    }

    [ GeneratedRegex( "&([A-Za-z][A-Za-z0-9]{0,63});", RegexOptions.CultureInvariant ) ]
    private static partial Regex NamedReference();
}
