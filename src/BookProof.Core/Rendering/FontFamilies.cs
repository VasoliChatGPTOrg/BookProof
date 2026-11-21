using System.Text;
using System.Text.RegularExpressions;
using AngleSharp.Css.Dom;
using AngleSharp.Css.Parser;

namespace BookProof.Core;

/// <summary>A font family a book declares with @font-face, and the book resource its first url() source names when the book holds it.</summary>
public sealed record BookFont( string Family, string? Resource );

/// <summary>Reads CSS font-family lists and the font families a book's stylesheets declare.</summary>
public static partial class FontFamilies
{
    [ GeneratedRegex( @"url\(\s*[""']?([^""')]+)[""']?\s*\)", RegexOptions.IgnoreCase ) ]
    private static partial Regex SourceUrl();

    /// <summary>The families of a CSS font-family value in priority order, unquoted, with an unquoted name's inner whitespace collapsed.</summary>
    public static ImmutableArray<string> Parse( string? value )
    {
        if ( string.IsNullOrWhiteSpace( value ) )
            return [];
        var families = ImmutableArray.CreateBuilder<string>();
        var name = new StringBuilder();
        char? quote = null;
        var quoted = false;
        foreach ( var character in value )
        {
            if ( quote is { } open )
            {
                if ( character == open )
                {
                    quote = null;
                }
                else
                {
                    name.Append( character );
                }
                continue;
            }
            if ( character is '"' or '\'' )
            {
                quote = character;
                quoted = true;
            }
            else if ( character == ',' )
            {
                Add();
            }
            else
            {
                name.Append( character );
            }
        }
        Add();
        return families.ToImmutable();

        void Add()
        {
            var family = quoted ? name.ToString().Trim() : string.Join( ' ', name.ToString().Split( ( char[]? ) null, StringSplitOptions.RemoveEmptyEntries ) );
            if ( family.Length > 0 )
            {
                families.Add( family );
            }
            name.Clear();
            quoted = false;
        }
    }

    /// <summary>The families declared with @font-face in the book's stylesheets and style elements, once each, by name.</summary>
    public static ImmutableArray<BookFont> Declared( Book book, CancellationToken cancellationToken = default )
    {
        var parser = new CssParser();
        var fonts = new Dictionary<string, BookFont>( StringComparer.OrdinalIgnoreCase );
        foreach ( var ( path, css ) in Stylesheets( book ) )
        {
            var rules = CssRules.Descendants( parser.ParseStyleSheet( css ).Rules, cancellationToken ).OfType<ICssFontFaceRule>();
            foreach ( var rule in rules )
            {
                if ( Parse( rule.Family ) is not [ var family, .. ] || fonts.ContainsKey( family ) )
                    continue;
                fonts[ family ] = new( family, SourceResource( book, path, rule.Source ) );
            }
        }
        return [ .. fonts.Values.OrderBy( font => font.Family, StringComparer.OrdinalIgnoreCase ) ];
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

    private static string? SourceResource( Book book, string stylesheetPath, string? source )
    {
        if ( source is null || SourceUrl().Match( source ) is not { Success: true } match )
            return null;
        var url = match.Groups[ 1 ].Value.Trim();
        if ( Book.IsRemote( url ) )
            return null;
        try
        {
            var path = Book.ResolvePath( stylesheetPath, url );
            return book.Resources.ContainsKey( path ) ? path : null;
        }
        catch ( InvalidDataException )
        {
            return null;
        }
    }
}
