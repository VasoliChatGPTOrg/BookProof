using System.Globalization;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using Avalonia.Media.Imaging;
using SkiaSharp;
using Svg.Skia;

namespace Vipl.BookProof.App.Documents.Images;

/// <summary>Converts a bounded, local-only SVG preview to pixels without changing any package resource.</summary>
internal static partial class BookSvg
{
    internal const int MaximumXmlCharacters = 1_000_000;
    private const int MaximumRasterBytes = 8 * 1024 * 1024;
    private const int MaximumDecodedPixels = 16_000_000;
    private const int MaximumSide = 2048;
    private const int MaximumDepth = 48;
    private const int MaximumVisits = 16_000;
    private const int MaximumEmbeddedImages = 8;
    private static readonly XNamespace Svg = XmlNamespaces.Svg;
    private static readonly XNamespace Xlink = XmlNamespaces.Xlink;

    private static readonly HashSet<string> Elements =
    [
        with( StringComparer.Ordinal ),
        "svg",
        "g",
        "defs",
        "symbol",
        "use",
        "path",
        "line",
        "polyline",
        "polygon",
        "rect",
        "circle",
        "ellipse",
        "image",
        "title",
        "desc",
        "text",
        "tspan",
        "linearGradient",
        "radialGradient",
        "stop",
        "clipPath",
        "mask",
        "pattern",
        "marker",
        "style"
    ];

    private static readonly HashSet<string> Attributes =
    [
        with( StringComparer.Ordinal ),
        "id",
        "class",
        "style",
        "width",
        "height",
        "x",
        "y",
        "viewBox",
        "preserveAspectRatio",
        "transform",
        "d",
        "points",
        "x1",
        "y1",
        "x2",
        "y2",
        "cx",
        "cy",
        "r",
        "rx",
        "ry",
        "fx",
        "fy",
        "fr",
        "fill",
        "fill-opacity",
        "fill-rule",
        "stroke",
        "stroke-width",
        "stroke-linecap",
        "stroke-linejoin",
        "stroke-miterlimit",
        "stroke-opacity",
        "stroke-dasharray",
        "stroke-dashoffset",
        "opacity",
        "visibility",
        "display",
        "color",
        "clip-path",
        "clip-rule",
        "clipPathUnits",
        "mask",
        "maskUnits",
        "maskContentUnits",
        "gradientUnits",
        "gradientTransform",
        "spreadMethod",
        "offset",
        "stop-color",
        "stop-opacity",
        "patternUnits",
        "patternContentUnits",
        "patternTransform",
        "marker-start",
        "marker-mid",
        "marker-end",
        "markerWidth",
        "markerHeight",
        "markerUnits",
        "refX",
        "refY",
        "orient",
        "dx",
        "dy",
        "rotate",
        "textLength",
        "lengthAdjust",
        "text-anchor",
        "dominant-baseline",
        "font-family",
        "font-size",
        "font-weight",
        "font-style",
        "text-decoration",
        "letter-spacing",
        "word-spacing",
        "space"
    ];

    // The function name is matched in either case without IgnoreCase, which the generator cannot combine with the quote
    // backreference; the identifier class already admits both cases.
    [ GeneratedRegex( @"[Uu][Rr][Ll]\s*\(\s*(['""]?)#([a-zA-Z0-9_.:-]+)\1\s*\)", RegexOptions.CultureInvariant ) ]
    private static partial Regex LocalPaint();

    [ GeneratedRegex( "^[a-zA-Z0-9_.:-]+$", RegexOptions.CultureInvariant ) ]
    private static partial Regex LocalId();

    internal static Bitmap? Render( string xml, string path, string? fragment, IReadOnlyDictionary<string, ImmutableArray<byte>> resources, double scale )
    {
        try
        {
            var root = ReadSvg( xml );
            if ( root is null )
                return null;
            var clean = Sanitize( root, path, resources );
            clean.SetAttributeValue( XNamespace.Xmlns + "xlink", Xlink.NamespaceName );
            if ( !SafeReferences( clean ) )
                return null;
            if ( fragment is { Length: > 0 } && ( !LocalId().IsMatch( fragment ) || !ShowFragment( clean, fragment ) ) )
                return null;
            if ( !clean.Descendants().Any( item => item.Name.LocalName is "path" or "line" or "polyline" or "polygon" or "rect" or "circle" or "ellipse" or "text"
                || item.Name.LocalName is "image" or "use" && item.Attribute( Xlink + "href" ) is not null ) )
                return null;
            SetIntrinsicSize( clean );
            using var stream = new MemoryStream();
            clean.Save( stream, SaveOptions.DisableFormatting );
            stream.Position = 0;
            using var svg = new SKSvg();
            return svg.Load( stream ) is { } picture ? Rasterize( picture, scale ) : null;
        }
        catch ( Exception error ) when ( error is XmlException or ArgumentException or InvalidOperationException or IOException or InvalidDataException or NotSupportedException or FormatException )
        {
            return null;
        }
    }

    private static XElement? ReadSvg( string xml )
    {
        var settings = new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null,
            MaxCharactersInDocument = MaximumXmlCharacters
        };
        using var scan = XmlReader.Create( new StringReader( xml ), settings );
        var visits = 0;
        while ( scan.Read() )
        {
            if ( scan.Depth > MaximumDepth || ++ visits > MaximumVisits )
                return null;
        }
        using var input = XmlReader.Create( new StringReader( xml ), settings );
        var root = XDocument.Load( input ).Root;
        return root?.Name.LocalName == HtmlTags.Svg ? root : null;
    }

    private static XElement Sanitize( XElement root, string path, IReadOnlyDictionary<string, ImmutableArray<byte>> resources )
    {
        var imageCount = 0;
        var visits = 0;
        return Copy( root, 0 ) ?? throw new InvalidDataException();

        XElement? Copy( XElement element, int depth )
        {
            if ( ++ visits > MaximumVisits || depth > MaximumDepth )
            {
                throw new InvalidDataException();
            }
            if ( element.Name.Namespace != Svg && element.Name.Namespace != XNamespace.None || !Elements.Contains( element.Name.LocalName ) )
                return null;
            var target = new XElement( Svg + element.Name.LocalName );
            foreach ( var attribute in element.Attributes().Where( attribute => !attribute.IsNamespaceDeclaration &&
                ( attribute.Name.Namespace == XNamespace.None || attribute.Name.Namespace == XNamespace.Xml && attribute.Name.LocalName == "space" ) &&
                Attributes.Contains( attribute.Name.LocalName ) && SafeCss( attribute.Value ) ) )
            {
                target.SetAttributeValue( attribute.Name, attribute.Value );
            }
            var link = ( string? ) element.Attribute( "href" ) ?? ( string? ) element.Attribute( Xlink + "href" );
            if ( element.Name.LocalName == "image" && link is not null && imageCount < MaximumEmbeddedImages )
            {
                if ( RasterData( path, link, resources ) is { } data )
                {
                    target.SetAttributeValue( Xlink + "href", data );
                    imageCount ++;
                }
            }
            else if ( link is { Length: > 1 } && link[ 0 ] == '#' && LocalId().IsMatch( link[ 1 .. ] ) )
            {
                target.SetAttributeValue( Xlink + "href", link );
            }
            if ( element.Name.LocalName == "style" )
            {
                if ( SafeCss( element.Value ) && !element.Value.Contains( "url", StringComparison.OrdinalIgnoreCase ) )
                {
                    target.Value = element.Value;
                }
                return target;
            }
            foreach ( var node in element.Nodes() )
            {
                switch ( node )
                {
                    case XElement child:
                        target.Add( Copy( child, depth + 1 ) );
                        break;
                    case XText text:
                        target.Add( new XText( text.Value ) );
                        break;
                }
            }
            return target;
        }
    }

    private static bool SafeCss( string value )
    {
        // Only fragment paint URLs survive. CSS escapes, comments, imports and external font rules are excluded.
        if ( value.Contains( '\\' ) || value.Contains( '@' ) || value.Contains( "/*", StringComparison.Ordinal ) )
            return false;
        return !LocalPaint().Replace( value, "" ).Contains( "url", StringComparison.OrdinalIgnoreCase );
    }

    private static string? RasterData( string path, string link, IReadOnlyDictionary<string, ImmutableArray<byte>> resources )
    {
        if ( Book.IsRemote( link ) || link.StartsWith( '/' ) || Uri.TryCreate( link, UriKind.Absolute, out _ ) ||
            !resources.TryGetValue( Book.ResolvePath( path, link ), out var bytes ) || bytes.IsDefaultOrEmpty || bytes.Length > MaximumRasterBytes )
            return null;
        using var stream = new MemoryStream( [ .. bytes ], writable: false );
        using var codec = SKCodec.Create( stream );
        if ( codec is null || ( long ) codec.Info.Width * codec.Info.Height > MaximumDecodedPixels )
            return null;
        var media = codec.EncodedFormat switch
        {
            SKEncodedImageFormat.Png => "image/png",
            SKEncodedImageFormat.Jpeg => "image/jpeg",
            SKEncodedImageFormat.Gif => "image/gif",
            SKEncodedImageFormat.Webp => "image/webp",
            _ => null
        };
        return media is null ? null : "data:" + media + ";base64," + Convert.ToBase64String( bytes.AsSpan() );
    }

    private static bool SafeReferences( XElement svg )
    {
        var ids = new Dictionary<string, XElement>( StringComparer.Ordinal );
        foreach ( var element in svg.DescendantsAndSelf() )
        {
            if ( ( string? ) element.Attribute( "id" ) is { } id && !ids.TryAdd( id, element ) )
                return false;
        }
        var stack = new HashSet<XElement>( ReferenceEqualityComparer.Instance );
        var visits = 0;
        return Visit( svg, 0 );

        bool Visit( XElement element, int depth )
        {
            if ( depth > MaximumDepth || ++ visits > MaximumVisits || !stack.Add( element ) )
                return false;
            var references = element.Attributes().SelectMany( attribute => attribute.Name == Xlink + "href" && attribute.Value.StartsWith( '#' )
                ? [ attribute.Value[ 1 .. ] ] : LocalPaint().Matches( attribute.Value ).Select( match => match.Groups[ 2 ].Value ) );
            var allowed = references.All( id => !ids.TryGetValue( id, out var target ) || Visit( target, depth + 1 ) ) &&
                element.Elements().All( child => Visit( child, depth + 1 ) );
            stack.Remove( element );
            return allowed;
        }
    }

    private static bool ShowFragment( XElement svg, string fragment )
    {
        if ( svg.Descendants().All( element => ( string? ) element.Attribute( "id" ) != fragment ) )
            return ( string? ) svg.Attribute( "id" ) == fragment;
        // The defs element receives copies of the children, which still belong to the svg until ReplaceNodes removes them.
        var defs = new XElement( Svg + "defs", svg.Elements() );
        svg.ReplaceNodes( defs, new XElement( Svg + "use", new XAttribute( Xlink + "href", "#" + fragment ) ) );
        return true;
    }

    private static void SetIntrinsicSize( XElement svg )
    {
        var width = Pixels( ( string? ) svg.Attribute( "width" ) );
        var height = Pixels( ( string? ) svg.Attribute( "height" ) );
        var view = ( ( string? ) svg.Attribute( "viewBox" ) ?? "" ).Split( [ ' ', ',', '\t', '\r', '\n' ], StringSplitOptions.RemoveEmptyEntries );
        var ratio = view.Length == 4 && Pixels( view[ 2 ] ) is { } viewWidth && Pixels( view[ 3 ] ) is { } viewHeight ? viewWidth / viewHeight : 2;
        width ??= height * ratio ?? ( view.Length == 4 ? Pixels( view[ 2 ] ) : null ) ?? 300;
        height ??= width / ratio;
        if ( width is not { } w || height is not { } h || w <= 0 || h <= 0 || !double.IsFinite( w ) || !double.IsFinite( h ) )
        {
            throw new InvalidDataException();
        }
        svg.SetAttributeValue( "width", w.ToString( CultureInfo.InvariantCulture ) );
        svg.SetAttributeValue( "height", h.ToString( CultureInfo.InvariantCulture ) );
    }

    private static double? Pixels( string? value ) => value is not null &&
        double.TryParse( value.EndsWith( "px", StringComparison.OrdinalIgnoreCase ) ? value[ .. ^ 2 ] : value,
            NumberStyles.Float, CultureInfo.InvariantCulture, out var number ) && number is > 0 and <= 100_000 ? number : null;

    private static Bitmap? Rasterize( SKPicture picture, double zoom )
    {
        var bounds = picture.CullRect;
        if ( !float.IsFinite( bounds.Width ) || !float.IsFinite( bounds.Height ) || bounds.Width <= 0 || bounds.Height <= 0 )
            return null;
        var scale = ( float ) Math.Min( zoom, MaximumSide / Math.Max( bounds.Width, bounds.Height ) );
        using var raster = new SKBitmap( Math.Max( 1, ( int ) Math.Ceiling( bounds.Width * scale ) ),
            Math.Max( 1, ( int ) Math.Ceiling( bounds.Height * scale ) ) );
        using var canvas = new SKCanvas( raster );
        canvas.Clear( SKColors.Transparent );
        canvas.Scale( scale );
        canvas.Translate( - bounds.Left, - bounds.Top );
        canvas.DrawPicture( picture );
        canvas.Flush();
        using var image = SKImage.FromBitmap( raster );
        using var png = image.Encode( SKEncodedImageFormat.Png, 100 );
        if ( png is null )
            return null;
        using var input = png.AsStream();
        return new Bitmap( input );
    }
}
