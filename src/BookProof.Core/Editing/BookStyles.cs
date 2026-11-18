using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using AngleSharp.Dom;
using AngleSharp.Css.Dom;
using AngleSharp.Css.Parser;

namespace BookProof.Core;

public sealed record NamedStyle( string Id, string Name, string? Tag, string ClassName, Dictionary<string, string> Properties )
{
    public override string ToString() => Name;

    [ JsonIgnore ] public string Selector => ( Tag ?? "" ) + "." + CssIdentifier( ClassName );

    [ JsonIgnore ] public string Css => Rule( Selector );

    internal string Rule( string selector ) => selector + " {\n" + string.Join( "\n", Properties.OrderBy( p => p.Key, StringComparer.Ordinal ).Select( p => $"  {p.Key}: {p.Value};" ) ) + "\n}";

    public static string CssIdentifier( string value )
    {
        var output = new StringBuilder();
        var index = 0;
        foreach ( var rune in value.EnumerateRunes() )
        {
            if ( rune.Value >= 128 || rune.Value is >= 'a' and <= 'z' or >= 'A' and <= 'Z' or '_' || index > 0 && rune.Value is >= '0' and <= '9' or '-' )
            {
                output.Append( rune );
            }
            else
            {
                output.Append( '\\' ).Append( rune.Value.ToString( "x", CultureInfo.InvariantCulture ) ).Append( ' ' );
            }

            index ++;
        }
        return output.ToString();
    }
}

/// <summary>Named styles have one reusable class and one rule in a registered EPUB stylesheet.</summary>
public static class BookStyles
{
    private const string Header = "/* BookProof named styles v2\n";
    private const string LegacyHeader = "/* BookProof named styles v1\n";
    private static readonly HashSet<string> Tags = [ "p", "h1", "h2", "h3", "h4", "h5", "h6", "blockquote" ];

    public static IReadOnlyList<NamedStyle> Defaults { get; } = CreateDefaults();

    public static IReadOnlyList<NamedStyle> Catalog( Book book )
    {
        var managed = ReadManaged( book ).Styles;
        var result = Defaults.Select( s => managed.FirstOrDefault( m => m.Id == s.Id ) ?? Copy( s ) ).ToList();
        result.AddRange( managed.Where( s => result.All( r => r.Id != s.Id ) ) );
        var classes = book.AllDocuments.SelectMany( d => DesignDocument.GetBlocks( d.Dom ) ).SelectMany( e => e.ClassList.Select( token => ( Token: token, Tag: e.LocalName ) ) ).GroupBy( x => x.Token, StringComparer.Ordinal ).OrderBy( g => g.Key, StringComparer.Ordinal );
        var rules = ReadSimpleRules( book );
        foreach ( var group in classes )
        {
            var token = group.Key;
            if ( result.Any( s => s.ClassName == token ) )
                continue;
            var tags = group.Select( x => x.Tag ).Distinct( StringComparer.Ordinal ).ToArray();
            var tag = tags.Length == 1 && Tags.Contains( tags[ 0 ] ) ? tags[ 0 ] : null;
            var style = new NamedStyle( "class:" + token, token, tag, token, [] );
            foreach ( var selector in new[] { "." + NamedStyle.CssIdentifier( token ), style.Selector }.Distinct() )
            {
                if ( rules.TryGetValue( selector, out var properties ) )
                {
                    foreach ( var pair in properties )
                    {
                        style.Properties[ pair.Key ] = pair.Value;
                    }
                }
            }

            result.Add( style );
        }
        return result;
    }

    private static Dictionary<string, Dictionary<string, string>> ReadSimpleRules( Book book )
    {
        var result = new Dictionary<string, Dictionary<string, string>>( StringComparer.Ordinal );
        var parser = new CssParser();
        foreach ( var css in book.AllDocuments.SelectMany( d => d.Dom.QuerySelectorAll( "style" ) ).Select( s => s.TextContent ).Distinct( StringComparer.Ordinal ) )
        {
            foreach ( var rule in parser.ParseStyleSheet( css ).Rules.OfType<ICssStyleRule>() )
            {
                foreach ( var selector in rule.SelectorText.Split( ',' ).Select( s => s.Trim() ) )
                {
                    if ( !result.TryGetValue( selector, out var values ) )
                    {
                        result[ selector ] = values = [];
                    }

                    foreach ( var property in rule.Style )
                    {
                        try
                        {
                            var safe = Validate( new( "import", "Imported style", null, "import", new()
                            {
                                [ property.Name ] = property.Value
                            } ) );
                            values[ property.Name ] = safe.Properties[ property.Name ];
                        }
                        catch ( InvalidDataException )
                        { /* Unsupported imported declarations remain in their original stylesheet. */
                        }
                    }
                }
            }
        }

        return result;
    }

    public static NamedStyle Copy( NamedStyle style ) => style with
    {
        Properties = new( style.Properties, StringComparer.Ordinal )
    };

    public static NamedStyle Validate( NamedStyle style )
    {
        if ( string.IsNullOrWhiteSpace( style.Id ) || style.Id.Length > 150 || string.IsNullOrWhiteSpace( style.Name ) || style.Name.Length > 100 )
        {
            throw new InvalidDataException( "A style needs a name of at most 100 characters and a stable ID." );
        }

        if ( style.Tag is not null && !Tags.Contains( style.Tag ) )
        {
            throw new InvalidDataException( "Unsupported paragraph style tag." );
        }

        if ( string.IsNullOrWhiteSpace( style.ClassName ) || style.ClassName.Any( c => char.IsWhiteSpace( c ) || char.IsControl( c ) ) || style.ClassName.Length > 150 )
        {
            throw new InvalidDataException( "A style needs a single valid class token." );
        }

        var normalized = new Dictionary<string, string>( StringComparer.Ordinal );
        foreach ( var ( property, raw ) in style.Properties )
        {
            var value = raw.Trim();
            var length = Regex.IsMatch( value, @"^-?(?:\d+(?:\.\d+)?|\.\d+)(?:em|rem|pt|px|%)$", RegexOptions.CultureInvariant ) || value == "0";
            var positiveLength = length && !value.StartsWith( '-' );
            var valid = property switch
            {
                "font-family" => Regex.IsMatch( value, "^(?:[\\p{L}_][\\p{L}\\p{N}_ -]*|'[\\p{L}\\p{N}_ -]+'|\"[\\p{L}\\p{N}_ -]+\")(?:\\s*,\\s*(?:[\\p{L}_][\\p{L}\\p{N}_ -]*|'[\\p{L}\\p{N}_ -]+'|\"[\\p{L}\\p{N}_ -]+\"))*$" ),
                "font-size" => positiveLength && value != "0",
                "font-weight" => value is "normal" or "bold" || Regex.IsMatch( value, "^[1-9]00$" ),
                "font-style" => value is "normal" or "italic" or "oblique",
                "text-decoration" => value is "none" or "underline" or "line-through" or "underline line-through",
                "text-align" => value is "left" or "center" or "right" or "justify" or "start" or "end",
                "color" or "background-color" => Regex.IsMatch( value, "^#(?:[0-9a-fA-F]{3}|[0-9a-fA-F]{6}|[0-9a-fA-F]{8})$" ) || value is "transparent" or "black" or "white",
                "line-height" => positiveLength || value == "normal" || decimal.TryParse( value, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var number ) && number > 0,
                "text-indent" => length,
                "margin-top" or "margin-bottom" or "margin-left" or "margin-right" => positiveLength,
                _ => false
            };
            if ( !valid )
            {
                throw new InvalidDataException( $"Unsupported {property} value: {value}" );
            }

            normalized[ property ] = value;
        }
        return style with
        {
            Name = style.Name.Trim(),
            Properties = normalized
        };
    }

    public static string Save( Book book, NamedStyle requested )
    {
        if ( !book.IsEpub )
        {
            throw new InvalidOperationException( "Named styles can only change the revision EPUB." );
        }

        var style = Validate( requested );
        var managed = ReadManaged( book );
        if ( managed.Styles.Any( s => s.Id != style.Id && s.ClassName == style.ClassName ) )
        {
            throw new InvalidDataException( "Another named style already owns this class." );
        }

        var styles = managed.Styles.Where( s => s.Id != style.Id ).Append( style ).OrderBy( s => s.Id, StringComparer.Ordinal ).ToList();
        var path = managed.Path ?? NewPath( book );
        book.Resources[ path ] = [ .. Encoding.UTF8.GetBytes( Serialize( styles ) ) ];
        var package = Book.ReadXml( book.Resources[ book.PackagePath! ] );
        var manifest = package.Descendants().First( e => e.Name.LocalName == "manifest" );
        if ( !manifest.Elements().Any( e => Book.ResolvePath( book.PackagePath!, ( string? ) e.Attribute( "href" ) ?? "" ) == path ) )
        {
            var id = "bookproof-styles";
            var suffix = 1;
            while ( manifest.Elements().Any( e => ( string? ) e.Attribute( "id" ) == id ) )
            {
                id = "bookproof-styles-" + suffix ++;
            }

            manifest.Add( new XElement( manifest.Name.Namespace + "item", new XAttribute( "id", id ), new XAttribute( "href", Relative( book.PackagePath!, path ) ), new XAttribute( "media-type", "text/css" ) ) );
            book.Resources[ book.PackagePath! ] = [ .. Encoding.UTF8.GetBytes( package.ToString( SaveOptions.DisableFormatting ) ) ];
        }
        foreach ( var document in book.AllDocuments )
        {
            if ( document.Dom.Head is null )
            {
                throw new InvalidDataException( document.Path + " needs an XHTML head for its stylesheet link." );
            }

            if ( !document.Dom.QuerySelectorAll( "link[rel~='stylesheet'][href]" ).Any( e => !Book.IsRemote( e.GetAttribute( "href" )! ) && Book.ResolvePath( document.Path, e.GetAttribute( "href" )! ) == path ) )
            {
                var link = document.Dom.CreateElement( "link" );
                link.SetAttribute( "rel", "stylesheet" );
                link.SetAttribute( "type", "text/css" );
                link.SetAttribute( "href", Relative( document.Path, path ) );
                document.Dom.Head.AppendChild( link );
                document.Dirty = true;
            }
        }
        return path;
    }

    internal static void Apply( Book book, string path, int index, NamedStyle style )
    {
        var document = book.AllDocuments.FirstOrDefault( d => d.Path == path ) ?? throw new InvalidDataException( "Select an XHTML paragraph." );
        var blocks = DesignDocument.GetBlocks( document.Dom );
        if ( index < 0 || index >= blocks.Count )
        {
            throw new InvalidDataException( "The selected paragraph no longer exists." );
        }

        var element = blocks[ index ];
        if ( style.Tag is not null && element.LocalName != style.Tag )
        {
            var replacement = document.Dom.CreateElement( style.Tag );
            if ( element.LocalName is "li" or "td" or "th" or "figcaption" )
            {
                // Retain list/table/caption containers and their identities; style their paragraph content.
                while ( element.FirstChild is not null )
                {
                    replacement.AppendChild( element.FirstChild );
                }

                element.AppendChild( replacement );
                element = replacement;
            }
            else
            {
                foreach ( var attribute in element.Attributes )
                {
                    replacement.SetAttribute( attribute.Name, attribute.Value );
                }

                while ( element.FirstChild is not null )
                {
                    replacement.AppendChild( element.FirstChild );
                }

                element.Replace( replacement );
                element = replacement;
            }
        }
        var owned = ReadManaged( book ).Styles.Select( s => s.ClassName ).Concat( Defaults.Select( s => s.ClassName ) ).Where( c => c.StartsWith( "bp-", StringComparison.Ordinal ) ).ToArray();
        foreach ( var token in owned )
        {
            element.ClassList.Remove( token );
        }

        element.ClassList.Add( style.ClassName );
        document.Dirty = true;
        if ( style.Properties.Count > 0 || !style.Id.StartsWith( "class:", StringComparison.Ordinal ) )
        {
            Save( book, style );
        }
    }

    private static ( string? Path, List<NamedStyle> Styles ) ReadManaged( Book book )
    {
        foreach ( var ( path, bytes ) in book.Resources.Where( r => r.Key.EndsWith( ".css", StringComparison.OrdinalIgnoreCase ) ) )
        {
            var css = Encoding.UTF8.GetString( bytes.AsSpan() );
            var legacy = css.StartsWith( LegacyHeader, StringComparison.Ordinal );
            var header = legacy ? LegacyHeader : Header;
            if ( !css.StartsWith( header, StringComparison.Ordinal ) )
                continue;
            var end = css.IndexOf( "\n*/", header.Length, StringComparison.Ordinal );
            if ( end < 0 )
            {
                throw new InvalidDataException( "The named styles catalog is damaged: " + path );
            }

            List<NamedStyle> styles;
            try
            {
                styles = JsonSerializer.Deserialize<List<NamedStyle>>( css[ header.Length .. end ] ) ?? throw new JsonException();
            }
            catch ( JsonException ex )
            {
                throw new InvalidDataException( "The named styles catalog is damaged: " + path, ex );
            }
            styles = styles.Select( Validate ).OrderBy( s => s.Id, StringComparer.Ordinal ).ToList();
            if ( styles.Select( s => s.Id ).Distinct().Count() != styles.Count || styles.Select( s => s.ClassName ).Distinct().Count() != styles.Count || css != Serialize( styles, legacy ) )
            {
                throw new InvalidDataException( "The generated named stylesheet was changed outside the style editor; preserve and review it in source before editing styles: " + path );
            }

            return ( path, styles );
        }
        return ( null, [] );
    }

    private static string Serialize( List<NamedStyle> styles, bool legacy = false )
    {
        // Escape slashes so user-defined names can never terminate the metadata comment.
        var metadata = JsonSerializer.Serialize( styles.Select( s => s with
        {
            Properties = s.Properties.OrderBy( p => p.Key, StringComparer.Ordinal ).ToDictionary()
        } ) ).Replace( "/", "\\u002F" );
        return ( legacy ? LegacyHeader : Header ) + metadata + "\n*/\n\n" + string.Join( "\n\n", styles.Select( s => legacy ? s.Rule( "." + NamedStyle.CssIdentifier( s.ClassName ) ) : s.Css ) ) + "\n";
    }

    private static string NewPath( Book book )
    {
        var directory = book.PackagePath!.Contains( '/' ) ? book.PackagePath[ .. ( book.PackagePath.LastIndexOf( '/' ) + 1 ) ] : "";
        var path = directory + "Styles/bookproof.css";
        var suffix = 1;
        while ( book.Resources.ContainsKey( path ) )
        {
            path = directory + "Styles/bookproof-" + suffix ++ + ".css";
        }

        return path;
    }

    private static string Relative( string from, string to )
    {
        var origin = from.Split( '/' )[ .. ^ 1 ];
        var target = to.Split( '/' );
        var shared = 0;
        while ( shared < origin.Length && shared < target.Length && origin[ shared ] == target[ shared ] )
        {
            shared ++;
        }

        return string.Concat( Enumerable.Repeat( "../", origin.Length - shared ) ) + string.Join( '/', target.Skip( shared ).Select( Uri.EscapeDataString ) );
    }

    private static IReadOnlyList<NamedStyle> CreateDefaults()
    {
        var styles = new List<NamedStyle>
        {
            new( "body",
                "Body text",
                "p",
                "bp-body",
                new()
            {
                [ "font-family" ] = "Georgia, serif",
    [ "font-size" ] = "1em",
    [ "font-weight" ] = "normal",
    [ "font-style" ] = "normal",
    [ "text-align" ] = "justify",
    [ "line-height" ] = "1.4",
    [ "text-indent" ] = "1.25em",
    [ "margin-top" ] = "0",
    [ "margin-bottom" ] = "0.5em"
            } )
        };
        var sizes = new[]
        {
            "2em",
            "1.6em",
            "1.4em",
            "1.2em",
            "1.1em",
            "1em"
        };
        for ( var i = 1; i <= 6; i ++ )
        {
            styles.Add( new( "heading-" + i,
                "Heading " + i,
                "h" + i,
                "bp-heading-" + i,
                new()
                {
                    [ "font-size" ] = sizes[ i - 1 ],
                    [ "font-weight" ] = "bold",
                    [ "text-align" ] = "left",
                    [ "line-height" ] = "1.2",
                    [ "text-indent" ] = "0",
                    [ "margin-top" ] = "1em",
                    [ "margin-bottom" ] = "0.5em"
                } ) );
        }

        styles.Add( new( "quote",
            "Quote",
            "blockquote",
            "bp-quote",
            new()
            {
                [ "font-style" ] = "italic",
                [ "text-indent" ] = "0",
                [ "margin-left" ] = "1.5em",
                [ "margin-right" ] = "1.5em",
                [ "margin-top" ] = "0.75em",
                [ "margin-bottom" ] = "0.75em"
            } ) );
        styles.Add( new( "subtitle",
            "Subtitle",
            "p",
            "bp-subtitle",
            new()
            {
                [ "font-style" ] = "italic",
                [ "font-size" ] = "1.2em",
                [ "text-align" ] = "center",
                [ "text-indent" ] = "0",
                [ "margin-bottom" ] = "1em"
            } ) );
        return styles;
    }
}
