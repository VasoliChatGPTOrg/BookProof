using System.Collections.Frozen;
using System.Xml.Linq;

namespace Vipl.BookProof.Markup;

public static class EpubFormat
{
    public const string Extension = ".epub";
    public const string HtmlExtension = ".html";
    private const string LegacyHtmlExtension = ".htm";
    public const string XhtmlExtension = ".xhtml";
    public const string TextExtension = ".txt";
    public const string CssExtension = ".css";
    public const string SvgExtension = ".svg";
    public const string PackageExtension = ".opf";
    public const string NcxExtension = ".ncx";
    public const string XmlExtension = ".xml";
    public const string JsonExtension = ".json";
    public const string ContainerDirectory = "META-INF/";
    public const string ContainerPath = ContainerDirectory + "container.xml";
    public const string EncryptionPath = ContainerDirectory + "encryption.xml";
    public const string MimetypePath = "mimetype";
    public const string MimeType = "application/epub+zip";
    public const string Html = "text/html";
    public const string Xhtml = "application/xhtml+xml";
    public const string PlainText = TextMediaPrefix + "plain";
    public const string Css = "text/css";
    public const string Svg = "image/svg+xml";
    private const string Xml = "application/xml";
    public const string Json = "application/json";
    public const string Utf8Parameter = "; charset=utf-8";
    public const string ImageMediaPrefix = "image/";
    public const string FontMediaPrefix = "font/";
    private const string TextMediaPrefix = "text/";
    private const string XmlMediaSuffix = "+xml";
    private const string OctetStream = "application/octet-stream";

    /// <summary>Resolves book-relative links without contacting a network resource.</summary>
    public const string DocumentBase = "https://bookproof.invalid/";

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
    public static string MediaTypeFor( string extension ) => MediaTypes.GetValueOrDefault( extension, OctetStream );

    public static bool IsStandaloneDocument( string extension ) => extension is HtmlExtension or LegacyHtmlExtension or XhtmlExtension;

    /// <summary>Whether a file of its own is a text without markup, such as the result of text recognition (#736).</summary>
    public static bool IsPlainText( string extension ) => extension == TextExtension;

    public static bool IsPackageDocument( string extension ) => extension is PackageExtension or NcxExtension or XmlExtension;

    public static bool IsTextMediaType( string media ) => media.StartsWith( TextMediaPrefix, StringComparison.OrdinalIgnoreCase )
        || media.EndsWith( XmlMediaSuffix, StringComparison.OrdinalIgnoreCase )
        || media == Xml;

    public static IEnumerable<XElement> PackageChildren( XDocument package, string section )
        => package.Descendants().Where( element => element.Name.LocalName == section ).Elements();
}
