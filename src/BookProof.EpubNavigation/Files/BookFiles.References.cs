using System.Text.RegularExpressions;

namespace Vipl.BookProof.EpubNavigation;

public static partial class BookFiles
{
    [ GeneratedRegex( """url\(\s*(?<quote>['"]?)(?<value>[^'"\)]+)\k<quote>\s*\)""" ) ]
    private static partial Regex CssUrl();

    [ GeneratedRegex( """@import\s+(?<quote>['"])(?<value>[^'"]+)\k<quote>""" ) ]
    private static partial Regex CssImport();

    /// <summary>A reference in one text resource to another resource, located at its value in the source.</summary>
    private sealed record ResourceReference( string From, int Start, int Length, string Target, string Suffix, bool Css );

    private static string? FragmentId( string suffix ) => suffix.StartsWith( '#' ) ? Uri.UnescapeDataString( suffix[ 1 .. ] ) : null;

    /// <summary>The link from <paramref name="from"/> to <paramref name="to"/>, which names the file itself when both are the same.</summary>
    private static string Link( string from, string to ) => SourceNavigation.Relative( from, to ) is { Length: > 0 } relative ? relative : Path.GetFileName( to );

    /// <summary>Every reference in the book's text resources, or only in <paramref name="only"/>, to another resource.</summary>
    private static IEnumerable<ResourceReference> References( Book book, string? only = null )
    {
        var paths = book.Resources.Keys.ToImmutableHashSet( StringComparer.Ordinal );
        foreach ( var path in only is null ? book.Resources.Keys.ToArray() : [ only ] )
        {
            if ( Text( book, path ) is not var ( source, css ) )
                continue;

            foreach ( var ( start, length, value ) in css ? CssValues( source ) : XmlValues( SourceXml.ReadWellFormed( source ) ) )
            {
                if ( Resolve( paths, path, value ) is { } resolved )
                {
                    yield return new( path, start, length, resolved.Target, resolved.Suffix, css );
                }
            }
        }
    }

    private static bool IsReference( SourceAttribute attribute ) => HtmlGrammar.ResourceReferenceAttributes.Contains( attribute.Local ) && attribute.Namespace is "" or XmlNamespaces.Xlink;

    /// <summary>The text of a file and whether it is a stylesheet; null for a file without text.</summary>
    internal static ( string Source, bool Css )? Text( Book book, string path ) =>
        book.FindResource( path ) is { IsText: true } resource ? ( book.GetResourceSource( path ), resource.MediaType == EpubFormat.Css ) : null;

    /// <summary>The values of a document or another XML file that name something in the book or outside it.</summary>
    internal static IEnumerable<( int Start, int Length, string Value )> XmlValues( SourceElement[] elements ) => elements
        .SelectMany( element => element.Attributes )
        .Where( IsReference )
        .Select( attribute => ( attribute.ValueStart, attribute.ValueLength, attribute.Value ) );

    /// <summary>The values of a stylesheet that name something in the book or outside it.</summary>
    internal static IEnumerable<( int Start, int Length, string Value )> CssValues( string source ) => CssUrl().Matches( source )
        .Concat( CssImport().Matches( source ) )
        .Select( match => match.Groups[ "value" ] )
        .Select( value => ( value.Index, value.Length, value.Value.Trim() ) );

    /// <summary>The resource a reference leads to and the query or fragment after its path; null for fragment-only, remote or missing targets.</summary>
    private static ( string Target, string Suffix )? Resolve( IReadOnlySet<string> paths, string from, string value )
    {
        var cut = value.IndexOfAny( [ '#', '?' ] );
        if ( cut == 0 || value.Length == 0 )
            return null;
        try
        {
            return ( SourceNavigation.Resolve( paths, from, value ).Path, cut < 0 ? "" : value[ cut .. ] );
        }
        catch ( InvalidDataException )
        {
            return null;
        }
    }
}
