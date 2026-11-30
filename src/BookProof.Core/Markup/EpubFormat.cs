using System.Collections.Frozen;
using System.Xml.Linq;

namespace BookProof.Core.Markup;

public static class EpubFormat
{
    public const string Extension = ".epub";
    public const string HtmlExtension = ".html";
    public const string LegacyHtmlExtension = ".htm";
    public const string XhtmlExtension = ".xhtml";
    internal const string CssExtension = ".css";
    internal const string SvgExtension = ".svg";
    internal const string PackageExtension = ".opf";
    internal const string NcxExtension = ".ncx";
    internal const string XmlExtension = ".xml";
    internal const string JsonExtension = ".json";
    internal const string ContainerDirectory = "META-INF/";
    internal const string ContainerPath = ContainerDirectory + "container.xml";
    internal const string MimetypePath = "mimetype";
    internal const string MimeType = "application/epub+zip";
    internal const string Html = "text/html";
    internal const string Xhtml = "application/xhtml+xml";
    internal const string Css = "text/css";
    internal const string Svg = "image/svg+xml";
    internal const string Xml = "application/xml";
    internal const string Json = "application/json";
    internal const string Utf8Parameter = "; charset=utf-8";
    internal const string ImageMediaPrefix = "image/";
    internal const string FontMediaPrefix = "font/";
    internal const string TextMediaPrefix = "text/";
    internal const string XmlMediaSuffix = "+xml";
    private const string OctetStream = "application/octet-stream";

    /// <summary>Resolves book-relative links without contacting a network resource.</summary>
    internal const string DocumentBase = "https://bookproof.invalid/";

    private static readonly FrozenDictionary<string, string> MediaTypes = new Dictionary<string, string>( StringComparer.Ordinal )
    {
        [ HtmlExtension ] = Html,
        [ LegacyHtmlExtension ] = Html,
        [ XhtmlExtension ] = Xhtml,
        [ CssExtension ] = Css,
        [ SvgExtension ] = Svg,
        [ ".png" ] = "image/png",
        [ ".jpg" ] = "image/jpeg",
        [ ".jpeg" ] = "image/jpeg",
        [ ".gif" ] = "image/gif",
        [ ".webp" ] = "image/webp",
        [ ".ttf" ] = "font/ttf",
        [ ".otf" ] = "font/otf",
        [ ".woff" ] = "font/woff",
        [ ".woff2" ] = "font/woff2",
        [ PackageExtension ] = "application/oebps-package+xml",
        [ NcxExtension ] = "application/x-dtbncx+xml",
        [ XmlExtension ] = Xml,
        [ JsonExtension ] = Json
    }.ToFrozenDictionary( StringComparer.Ordinal );

    /// <summary>Infers a media type from a lowercase extension when the manifest does not declare one.</summary>
    internal static string MediaTypeFor( string extension ) => MediaTypes.GetValueOrDefault( extension, OctetStream );

    internal static bool IsStandaloneDocument( string extension ) => extension is HtmlExtension or LegacyHtmlExtension or XhtmlExtension;

    internal static bool IsPackageDocument( string extension ) => extension is PackageExtension or NcxExtension or XmlExtension;

    internal static bool IsTextMediaType( string media ) => media.StartsWith( TextMediaPrefix, StringComparison.OrdinalIgnoreCase )
        || media.EndsWith( XmlMediaSuffix, StringComparison.OrdinalIgnoreCase )
        || media == Xml;

    internal static IEnumerable<XElement> PackageChildren( XDocument package, string section )
        => package.Descendants().Where( element => element.Name.LocalName == section ).Elements();
}
