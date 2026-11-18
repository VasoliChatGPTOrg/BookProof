using System.Xml.Linq;

namespace BookProof.Core.Markup;

internal static class EpubFormat
{
    internal const string Extension = ".epub";
    internal const string ContainerPath = "META-INF/container.xml";
    internal const string MimetypePath = "mimetype";
    internal const string MimeType = "application/epub+zip";
    internal const string Html = "text/html";
    internal const string Xhtml = "application/xhtml+xml";
    internal const string Css = "text/css";
    internal const string CssExtension = ".css";

    internal static IEnumerable<XElement> PackageChildren( XDocument package, string section )
        => package.Descendants().Where( element => element.Name.LocalName == section ).Elements();
}
