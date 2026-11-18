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

    public static IReadOnlyList<NamedStyle> Defaults { get; } = CreateDefaults();

    public static IReadOnlyList<NamedStyle> Catalog( Book book )
    {
        var managed = ReadManaged( book ).Styles;
        var result = Defaults.Select( s => managed.FirstOrDefault( m => m.Id == s.Id ) ?? Copy( s ) ).ToList();
        result.AddRange( managed.Where( s => result.All( r => r.Id != s.Id ) ) );
        var classes = book.AllDocuments
            .SelectMany( document => DesignDocument.GetBlocks( document.Dom ) )
            .SelectMany( element => element.ClassList.Select( token => ( Token: token, Tag: element.LocalName ) ) )
            .GroupBy( entry => entry.Token, StringComparer.Ordinal )
            .OrderBy( group => group.Key, StringComparer.Ordinal );
        var rules = ReadSimpleRules( book );
        foreach ( var group in classes )
        {
            var token = group.Key;
            if ( result.Any( s => s.ClassName == token ) )
                continue;
            var tags = group.Select( x => x.Tag ).Distinct( StringComparer.Ordinal ).ToArray();
            var tag = tags.Length == 1 && HtmlGrammar.StyleBlocks.Contains( tags[ 0 ] ) ? tags[ 0 ] : null;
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
        foreach ( var css in book.AllDocuments.SelectMany( d => d.Dom.QuerySelectorAll( HtmlTags.Style ) ).Select( s => s.TextContent ).Distinct( StringComparer.Ordinal ) )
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
            throw new InvalidDataException( ErrorText.AStyleNeedsANameOfAtMost100 );
        }

        if ( style.Tag is not null && !HtmlGrammar.StyleBlocks.Contains( style.Tag ) )
        {
            throw new InvalidDataException( ErrorText.UnsupportedParagraphStyleTag );
        }

        if ( string.IsNullOrWhiteSpace( style.ClassName ) || style.ClassName.Any( c => char.IsWhiteSpace( c ) || char.IsControl( c ) ) || style.ClassName.Length > 150 )
        {
            throw new InvalidDataException( ErrorText.AStyleNeedsASingleValidClassToken );
        }

        var normalized = new Dictionary<string, string>( StringComparer.Ordinal );
        foreach ( var ( property, raw ) in style.Properties )
        {
            var value = raw.Trim();
            var length = Regex.IsMatch( value, @"^-?(?:\d+(?:\.\d+)?|\.\d+)(?:em|rem|pt|px|%)$", RegexOptions.CultureInvariant ) || value == "0";
            var positiveLength = length && !value.StartsWith( '-' );
            var valid = property switch
            {
                CssProperties.FontFamily => Regex.IsMatch( value, "^(?:[\\p{L}_][\\p{L}\\p{N}_ -]*|'[\\p{L}\\p{N}_ -]+'|\"[\\p{L}\\p{N}_ -]+\")(?:\\s*,\\s*(?:[\\p{L}_][\\p{L}\\p{N}_ -]*|'[\\p{L}\\p{N}_ -]+'|\"[\\p{L}\\p{N}_ -]+\"))*$" ),
                CssProperties.FontSize => positiveLength && value != "0",
                CssProperties.FontWeight => value is "normal" or "bold" || Regex.IsMatch( value, "^[1-9]00$" ),
                CssProperties.FontStyle => value is "normal" or "italic" or "oblique",
                CssProperties.TextDecoration => value is "none" or "underline" or "line-through" or "underline line-through",
                CssProperties.TextAlign => value is "left" or "center" or "right" or "justify" or "start" or "end",
                CssProperties.Color or CssProperties.BackgroundColor => Regex.IsMatch( value, "^#(?:[0-9a-fA-F]{3}|[0-9a-fA-F]{6}|[0-9a-fA-F]{8})$" ) || value is "transparent" or "black" or "white",
                CssProperties.LineHeight => positiveLength || value == "normal" || decimal.TryParse( value, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var number ) && number > 0,
                CssProperties.TextIndent => length,
                CssProperties.MarginTop or CssProperties.MarginBottom or CssProperties.MarginLeft or CssProperties.MarginRight => positiveLength,
                _ => false
            };
            if ( !valid )
            {
                throw new InvalidDataException( ErrorText.Format( ErrorText.UnsupportedValue, property, value ) );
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
            throw new InvalidOperationException( ErrorText.NamedStylesCanOnlyChangeTheRevisionEPUB );
        }

        var style = Validate( requested );
        var managed = ReadManaged( book );
        if ( managed.Styles.Any( s => s.Id != style.Id && s.ClassName == style.ClassName ) )
        {
            throw new InvalidDataException( ErrorText.AnotherNamedStyleAlreadyOwnsThisClass );
        }

        var styles = managed.Styles.Where( s => s.Id != style.Id ).Append( style ).OrderBy( s => s.Id, StringComparer.Ordinal ).ToList();
        var path = managed.Path ?? NewPath( book );
        book.Resources[ path ] = [ .. Encoding.UTF8.GetBytes( Serialize( styles ) ) ];
        var package = Book.ReadXml( book.Resources[ book.PackagePath! ] );
        var manifest = package.Descendants().First( e => e.Name.LocalName == EpubElements.Manifest );
        if ( !manifest.Elements().Any( e => Book.ResolvePath( book.PackagePath!, ( string? ) e.Attribute( MarkupAttributes.Href ) ?? "" ) == path ) )
        {
            var id = "bookproof-styles";
            var suffix = 1;
            while ( manifest.Elements().Any( e => ( string? ) e.Attribute( MarkupAttributes.Id ) == id ) )
            {
                id = "bookproof-styles-" + suffix ++;
            }

            manifest.Add( new XElement( manifest.Name.Namespace + EpubElements.Item,
                new XAttribute( MarkupAttributes.Id, id ),
                new XAttribute( MarkupAttributes.Href, Relative( book.PackagePath!, path ) ),
                new XAttribute( MarkupAttributes.MediaType, EpubFormat.Css ) ) );
            book.Resources[ book.PackagePath! ] = [ .. Encoding.UTF8.GetBytes( package.ToString( SaveOptions.DisableFormatting ) ) ];
        }
        foreach ( var document in book.AllDocuments )
        {
            if ( document.Dom.Head is null )
            {
                throw new InvalidDataException( ErrorText.Format( ErrorText.NeedsAnXHTMLHeadForItsStylesheetLink, document.Path ) );
            }

            if ( !document.Dom.QuerySelectorAll( HtmlGrammar.StylesheetLinks ).Any( e => !Book.IsRemote( e.GetAttribute( MarkupAttributes.Href )! ) && Book.ResolvePath( document.Path, e.GetAttribute( MarkupAttributes.Href )! ) == path ) )
            {
                var link = document.Dom.CreateElement( HtmlTags.Link );
                link.SetAttribute( MarkupAttributes.Rel, HtmlGrammar.StylesheetRelation );
                link.SetAttribute( MarkupAttributes.Type, EpubFormat.Css );
                link.SetAttribute( MarkupAttributes.Href, Relative( document.Path, path ) );
                document.Dom.Head.AppendChild( link );
                document.Dirty = true;
            }
        }
        return path;
    }

    internal static void Apply( Book book, string path, int index, NamedStyle style )
    {
        var document = book.AllDocuments.FirstOrDefault( d => d.Path == path ) ?? throw new InvalidDataException( ErrorText.SelectAnXHTMLParagraph );
        var blocks = DesignDocument.GetBlocks( document.Dom );
        if ( index < 0 || index >= blocks.Count )
        {
            throw new InvalidDataException( ErrorText.TheSelectedParagraphNoLongerExists );
        }

        var element = blocks[ index ];
        if ( style.Tag is not null && element.LocalName != style.Tag )
        {
            var replacement = document.Dom.CreateElement( style.Tag );
            if ( element.LocalName is HtmlTags.ListItem or HtmlTags.TableCell or HtmlTags.TableHeader or HtmlTags.FigureCaption )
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
        var owned = ReadManaged( book ).Styles
            .Select( s => s.ClassName )
            .Concat( Defaults.Select( s => s.ClassName ) )
            .Where( c => c.StartsWith( "bp-", StringComparison.Ordinal ) )
            .ToArray();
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
                throw new InvalidDataException( ErrorText.Format( ErrorText.TheNamedStylesCatalogIsDamaged, path ) );
            }

            List<NamedStyle> styles;
            try
            {
                styles = JsonSerializer.Deserialize<List<NamedStyle>>( css[ header.Length .. end ] ) ?? throw new JsonException();
            }
            catch ( JsonException ex )
            {
                throw new InvalidDataException( ErrorText.Format( ErrorText.TheNamedStylesCatalogIsDamaged, path ), ex );
            }
            styles = styles.Select( Validate ).OrderBy( s => s.Id, StringComparer.Ordinal ).ToList();
            if ( styles.Select( s => s.Id ).Distinct().Count() != styles.Count || styles.Select( s => s.ClassName ).Distinct().Count() != styles.Count || css != Serialize( styles, legacy ) )
            {
                throw new InvalidDataException( ErrorText.Format( ErrorText.TheGeneratedNamedStylesheetWasChangedOutsideTheStyle, path ) );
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
                HtmlTags.Paragraph,
                "bp-body",
                new()
            {
                [ CssProperties.FontFamily ] = "Georgia, serif",
                [ CssProperties.FontSize ] = "1em",
                [ CssProperties.FontWeight ] = "normal",
                [ CssProperties.FontStyle ] = "normal",
                [ CssProperties.TextAlign ] = "justify",
                [ CssProperties.LineHeight ] = "1.4",
                [ CssProperties.TextIndent ] = "1.25em",
                [ CssProperties.MarginTop ] = "0",
                [ CssProperties.MarginBottom ] = "0.5em"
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
                HtmlGrammar.Headings[ i - 1 ],
                "bp-heading-" + i,
                new()
                {
                    [ CssProperties.FontSize ] = sizes[ i - 1 ],
                    [ CssProperties.FontWeight ] = "bold",
                    [ CssProperties.TextAlign ] = "left",
                    [ CssProperties.LineHeight ] = "1.2",
                    [ CssProperties.TextIndent ] = "0",
                    [ CssProperties.MarginTop ] = "1em",
                    [ CssProperties.MarginBottom ] = "0.5em"
                } ) );
        }

        styles.Add( new( "quote",
            "Quote",
            "blockquote",
            "bp-quote",
            new()
            {
                [ CssProperties.FontStyle ] = "italic",
                [ CssProperties.TextIndent ] = "0",
                [ CssProperties.MarginLeft ] = "1.5em",
                [ CssProperties.MarginRight ] = "1.5em",
                [ CssProperties.MarginTop ] = "0.75em",
                [ CssProperties.MarginBottom ] = "0.75em"
            } ) );
        styles.Add( new( "subtitle",
            "Subtitle",
            HtmlTags.Paragraph,
            "bp-subtitle",
            new()
            {
                [ CssProperties.FontStyle ] = "italic",
                [ CssProperties.FontSize ] = "1.2em",
                [ CssProperties.TextAlign ] = "center",
                [ CssProperties.TextIndent ] = "0",
                [ CssProperties.MarginBottom ] = "1em"
            } ) );
        return styles;
    }
}
