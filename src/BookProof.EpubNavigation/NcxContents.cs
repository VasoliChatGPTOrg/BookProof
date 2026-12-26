using System.Globalization;
using System.Numerics;
using System.Security;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using Vipl.BookProof.EpubNavigation.Localization;

namespace Vipl.BookProof.EpubNavigation;

/// <summary>Reads the navigation map of the legacy EPUB navigation file, and appends a spine entry without rebuilding its existing lists.</summary>
public static partial class NcxContents
{
    private const string NavigationMap = "navMap", NavigationPoint = "navPoint", NavigationLabel = "navLabel";
    private const string Text = "text", Content = "content", PlayOrder = "playOrder", Source = "src";
    private const string IdStem = "bookproof-bibliography";

    [ GeneratedRegex( @"\s+" ) ]
    private static partial Regex Whitespace();

    /// <summary>
    /// The navigation points in document order, nested as the file nests them, with the text of their labels; none when the file is not
    /// well-formed. A point without a label or a target gives no entry, its children still do.
    /// </summary>
    public static ImmutableArray<TocEntry> ReadEntries( string source )
    {
        XElement? map;
        try
        {
            using var reader = SourceText.ReadXml( source );
            map = XDocument.Load( reader ).Root?.Element( Name( NavigationMap ) );
        }
        catch ( XmlException )
        {
            return [];
        }

        return [ .. Entries( map, 0 ) ];

        static IEnumerable<TocEntry> Entries( XElement? parent, int depth ) => parent?.Elements( Name( NavigationPoint ) ).SelectMany( point =>
        {
            var label = Whitespace().Replace( point.Element( Name( NavigationLabel ) )?.Element( Name( Text ) )?.Value ?? "", " " ).Trim();
            var href = ( string? ) point.Element( Name( Content ) )?.Attribute( Source ) ?? "";
            var children = Entries( point, depth + 1 );
            return label.Length == 0 || href.Length == 0 ? children : children.Prepend( new( label, href, depth ) );
        } ) ?? [];

        static XName Name( string localName ) => XName.Get( localName, XmlNamespaces.Ncx );
    }

    public static Task<Book> AppendDocumentAsync( Book book, string ncxPath, string documentPath, string label, CancellationToken ct )
    {
        var source = book.GetResourceSource( ncxPath );
        var elements = SourceXml.Read( source, ct ).ToArray();
        var map = elements.FirstOrDefault( element => element is { Namespace: XmlNamespaces.Ncx, Local: NavigationMap, Depth: 1, Empty: false } )
            ?? throw new BookOperationRefusedException( EpubNavigationErrors.BibliographyNeedsNcxNavigationMap );
        var prefix = map.Name[ .. ^ map.Local.Length ];
        var id = FreeId( elements );
        var order = LargestPlayOrder( elements );
        var play = order > 0 ? string.Create( CultureInfo.InvariantCulture, $" {PlayOrder}=\"{order + 1}\"" ) : "";
        var href = SecurityElement.Escape( SourceNavigation.Relative( ncxPath, documentPath ) );
        var point = $"<{prefix}{NavigationPoint} {MarkupAttributes.Id}=\"{id}\"{play}>"
            + $"<{prefix}{NavigationLabel}><{prefix}{Text}>{SecurityElement.Escape( label )}</{prefix}{Text}></{prefix}{NavigationLabel}>"
            + $"<{prefix}{Content} {Source}=\"{href}\"/></{prefix}{NavigationPoint}>";
        return book.ApplyTextSourcesAsync( [ new( ncxPath, source.Insert( map.CloseStart, point ) ) ], ct );
    }

    private static string FreeId( IEnumerable<SourceElement> elements )
    {
        var ids = elements.Select( element => element.Id ).OfType<string>().ToHashSet( StringComparer.Ordinal );
        var id = IdStem;
        for ( var suffix = 2; ids.Contains( id ); suffix ++ )
        {
            id = string.Create( CultureInfo.InvariantCulture, $"{IdStem}-{suffix}" );
        }

        return id;
    }

    /// <summary>NCX play order is shared with page and other targets. A file without it continues to omit it.</summary>
    private static BigInteger LargestPlayOrder( IEnumerable<SourceElement> elements ) =>
        elements.Where( element => element.Namespace == XmlNamespaces.Ncx ).Aggregate( BigInteger.Zero,
            ( largest, element ) =>
            BigInteger.TryParse( element.Attribute( PlayOrder, "" ), NumberStyles.Integer, CultureInfo.InvariantCulture, out var order )
                ? BigInteger.Max( largest, order )
                : largest );
}
