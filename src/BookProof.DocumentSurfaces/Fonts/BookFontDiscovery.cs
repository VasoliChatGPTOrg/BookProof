using System.Text;
using System.Text.RegularExpressions;
using AngleSharp.Css.Dom;
using AngleSharp.Css.Parser;

namespace Vipl.BookProof.DocumentSurfaces;

/// <summary>A font family a book declares with @font-face, and the book resources its rules' local url() sources name, in declaration order.</summary>
public sealed record BookFont( string Family, ImmutableArray<string> Resources );

/// <summary>Collects local font sources for the document renderer.</summary>
public static partial class BookFontDiscovery
{
    [ GeneratedRegex( """url\(\s*["']?([^"')]+)["']?\s*\)""", RegexOptions.IgnoreCase ) ]
    private static partial Regex SourceUrl();

    /// <summary>The families declared with @font-face in the book's stylesheets and style elements, once each by name, with every face they name.</summary>
    public static ImmutableArray<BookFont> Declared( Book book, CancellationToken cancellationToken = default )
    {
        var parser = new CssParser();
        var fonts = new Dictionary<string, ( string Family, List<string> Resources )>( StringComparer.OrdinalIgnoreCase );
        foreach ( var ( path, css ) in Stylesheets( book ) )
        {
            var rules = CssRules.Descendants( parser.ParseStyleSheet( css ).Rules, cancellationToken ).OfType<ICssFontFaceRule>();
            foreach ( var rule in rules )
            {
                if ( FontFamilies.Parse( rule.Family ) is not [ var family, .. ] )
                    continue;
                if ( !fonts.TryGetValue( family, out var font ) )
                {
                    fonts[ family ] = font = ( family, [] );
                }
                font.Resources.AddRange( [ .. SourceResources( book, path, rule.Source ).Except( font.Resources ) ] );
            }
        }
        return [ .. fonts.Values
            .OrderBy( font => font.Family, StringComparer.OrdinalIgnoreCase )
            .Select( font => new BookFont( font.Family, [ .. font.Resources ] ) ) ];
    }

    private static IEnumerable<( string Path, string Css )> Stylesheets( Book book )
    {
        foreach ( var path in book.StylesheetPaths )
        {
            if ( Readable( book.Resources[ path ] ) is { } css )
            {
                yield return ( path, css );
            }
        }
        foreach ( var document in book.AllDocuments )
        {
            var styles = document.Dom.QuerySelectorAll( HtmlTags.Style )
                .Where( style => !style.HasAttribute( MarkupAttributes.DataBookproofInjected ) );
            foreach ( var style in styles )
            {
                yield return ( document.Path, style.TextContent );
            }
        }
    }

    /// <summary>A stylesheet's text, or null when its bytes do not decode; font discovery skips such a stylesheet.</summary>
    private static string? Readable( ImmutableArray<byte> bytes )
    {
        try
        {
            return Book.Decode( bytes );
        }
        catch ( DecoderFallbackException )
        {
            return null;
        }
    }

    /// <summary>The book resources that the local url() sources of one @font-face rule name, in their order.</summary>
    private static IEnumerable<string> SourceResources( Book book, string stylesheetPath, string? source )
    {
        if ( source is null )
        {
            yield break;
        }
        foreach ( Match match in SourceUrl().Matches( source ) )
        {
            if ( Resolve( stylesheetPath, match.Groups[ 1 ].Value.Trim() ) is { } path && book.Resources.ContainsKey( path ) )
            {
                yield return path;
            }
        }
    }

    private static string? Resolve( string stylesheetPath, string url )
    {
        if ( Book.IsRemote( url ) )
            return null;
        try
        {
            return Book.ResolvePath( stylesheetPath, url );
        }
        catch ( InvalidDataException )
        {
            return null;
        }
    }
}
