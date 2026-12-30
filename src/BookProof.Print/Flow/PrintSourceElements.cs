using System.Globalization;
using System.Text.RegularExpressions;
using System.Xml;
using AngleSharp.Dom;

namespace Vipl.BookProof.Print;

/// <summary>Reads a content document as the print does and names each element the document states by its place in the source.</summary>
internal static partial class PrintSourceElements
{
    [ GeneratedRegex( """\bxmlns:(?<prefix>[\w.-]+)\s*=\s*(?<quote>["'])\s*(?<uri>[^"']*?)\s*\k<quote>""", RegexOptions.CultureInvariant ) ]
    private static partial Regex Bindings();

    /// <summary>The name of a tag that has a prefix. A comment or literal text is matched whole, so that nothing in it is taken for a tag.</summary>
    [ GeneratedRegex( @"<!--.*?-->|<!\[CDATA\[.*?\]\]>|(?<=</?)(?<prefix>[\w.-]+):(?<name>[\w.-]+)", RegexOptions.CultureInvariant | RegexOptions.Singleline ) ]
    private static partial Regex PrefixedNames();

    /// <summary>Parses the text of a content document with the place of every element in it.</summary>
    internal static IDocument Parse( string source ) => SourceDom.Parse( WithoutPrefixes( source ) );

    /// <summary>
    /// The source with the plain names of the XHTML, SVG and MathML elements it writes with a prefix. The parser reads HTML, where <c>m:math</c> is
    /// an unknown element and an attribute such as <c>viewBox</c> of <c>svg:svg</c> loses its letter case. Spaces take the room of the prefix, so
    /// that every element keeps its place in the source.
    /// </summary>
    private static string WithoutPrefixes( string source )
    {
        var known = Bindings().Matches( source )
            .GroupBy( binding => binding.Groups[ "prefix" ].Value, binding => binding.Groups[ "uri" ].Value, StringComparer.Ordinal )
            .Where( binding => binding.All( uri => uri is XmlNamespaces.Xhtml or XmlNamespaces.Svg or XmlNamespaces.MathMl ) )
            .Select( binding => binding.Key )
            .ToHashSet( StringComparer.Ordinal );
        return known.Count == 0 ? source : PrefixedNames().Replace( source,
            match => known.Contains( match.Groups[ "prefix" ].Value ) ? match.Groups[ "name" ].Value.PadRight( match.Length ) : match.Value );
    }

    /// <summary>
    /// Every element below the document element that the source contains with its anchor: its ID when it is an XML name the document
    /// uses once, and its element path, whose positions count the preceding siblings of the same name as the source has them.
    /// </summary>
    internal static IEnumerable<( IElement Element, StructureAnchor Anchor )> Anchors( IDocument document, string path )
    {
        var unique = document.All
            .Select( element => element.Id )
            .OfType<string>()
            .GroupBy( id => id, StringComparer.Ordinal )
            .Where( group => group.Count() == 1 && IsXmlName( group.Key ) )
            .Select( group => group.Key )
            .ToHashSet( StringComparer.Ordinal );
        var root = document.DocumentElement;
        return Describe( root, "/" + root.LocalName )
            .Select( described => ( described.Element, new StructureAnchor( path, described.Element.Id is { } id && unique.Contains( id ) ? id : null, described.Path ) ) );
    }

    private static IEnumerable<( IElement Element, string Path )> Describe( IElement parent, string parentPath )
    {
        var positions = new Dictionary<string, int>( StringComparer.Ordinal );
        foreach ( var child in SourceChildren( parent ) )
        {
            var position = positions[ child.LocalName ] = positions.GetValueOrDefault( child.LocalName ) + 1;
            var path = string.Create( CultureInfo.InvariantCulture, $"{parentPath}/{child.LocalName}[{position}]" );
            yield return ( child, path );
            foreach ( var descendant in Describe( child, path ) )
            {
                yield return descendant;
            }
        }
    }

    private static IEnumerable<IElement> SourceChildren( IElement parent ) =>
        parent.Children.SelectMany( child => DesignDocument.SourceStart( child ) is null ? SourceChildren( child ) : [ child ] );

    private static bool IsXmlName( string id ) => id.Length > 0 && XmlConvert.IsStartNCNameChar( id[ 0 ] ) && id.All( XmlConvert.IsNCNameChar );
}
