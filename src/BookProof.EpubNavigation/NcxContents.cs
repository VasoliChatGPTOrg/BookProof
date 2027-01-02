using System.Globalization;
using System.Numerics;
using System.Security;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using Vipl.BookProof.EpubNavigation.Localization;

namespace Vipl.BookProof.EpubNavigation;

/// <summary>Reads the navigation map of the legacy EPUB navigation file, and inserts a spine entry without rebuilding its existing lists.</summary>
public static partial class NcxContents
{
    private const string NavigationMap = "navMap", NavigationPoint = "navPoint", NavigationLabel = "navLabel";
    private const string Text = "text", Content = "content", PlayOrder = "playOrder", Source = "src";
    private const string PageTarget = "pageTarget", NavigationTarget = "navTarget";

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
        => InsertDocumentAsync( book, ncxPath, documentPath, label, null, "bookproof-bibliography", ct );

    internal static Task<Book> InsertDocumentAsync( Book book, string ncxPath, string documentPath, string label, string? after, string idStem, CancellationToken ct )
    {
        var source = book.GetResourceSource( ncxPath );
        var elements = SourceXml.Read( source, ct ).ToArray();
        var map = elements.FirstOrDefault( element => element is { Namespace: XmlNamespaces.Ncx, Local: NavigationMap, Depth: 1, Empty: false } )
            ?? throw new BookOperationRefusedException( EpubNavigationErrors.BibliographyNeedsNcxNavigationMap );
        var prefix = map.Name[ .. ^ map.Local.Length ];
        var id = FreeId( elements, idStem );
        var offset = after is null ? map.CloseStart : PreviousPoint( elements, map, ncxPath, after )?.End ?? map.CloseStart;
        List<( int Start, int Length, string Text )> edits = [];
        var order = ReservePlayOrder( elements, offset, edits );
        var play = order > 0 ? string.Create( CultureInfo.InvariantCulture, $" {PlayOrder}=\"{order}\"" ) : "";
        var href = SecurityElement.Escape( SourceNavigation.Relative( ncxPath, documentPath ) );
        var point = $"<{prefix}{NavigationPoint} {MarkupAttributes.Id}=\"{id}\"{play}>"
            + $"<{prefix}{NavigationLabel}><{prefix}{Text}>{SecurityElement.Escape( label )}</{prefix}{Text}></{prefix}{NavigationLabel}>"
            + $"<{prefix}{Content} {Source}=\"{href}\"/></{prefix}{NavigationPoint}>";
        edits.Add( ( offset, 0, point ) );
        var updated = SourceText.Splice( source, edits.OrderBy( edit => edit.Start ), ct );
        return book.ApplyTextSourcesAsync( [ new( ncxPath, updated ) ], ct );
    }

    /// <summary>Match the EPUB 3 TOC's shallowest link and insert a sibling after its entire subtree.</summary>
    private static SourceElement? PreviousPoint( SourceElement[] elements, SourceElement map, string ncxPath, string after )
    {
        var target = elements
            .Where( element => element is { Namespace: XmlNamespaces.Ncx, Local: Content }
                && element.Start > map.Start && element.End <= map.CloseStart
                && Book.FindPath( ncxPath, element.Attribute( Source, "" ) ) == after )
            .MinBy( element => element.Depth );
        return target is null ? null : elements.FirstOrDefault( element => element is { Namespace: XmlNamespaces.Ncx, Local: NavigationPoint }
            && element.Depth == target.Depth - 1 && element.Start < target.Start && element.End > target.End );
    }

    private static string FreeId( IEnumerable<SourceElement> elements, string stem )
    {
        var ids = elements.Select( element => element.Id ).OfType<string>().ToHashSet( StringComparer.Ordinal );
        var id = stem;
        for ( var suffix = 2; ids.Contains( id ); suffix ++ )
        {
            id = string.Create( CultureInfo.InvariantCulture, $"{stem}-{suffix}" );
        }

        return id;
    }

    /// <summary>NCX play order is shared with page and other targets. A file without it continues to omit it.</summary>
    private static BigInteger ReservePlayOrder( SourceElement[] elements, int offset, List<( int Start, int Length, string Text )> edits )
    {
        List<( SourceAttribute Attribute, BigInteger Order )> orders = [];
        BigInteger? next = null;
        foreach ( var element in elements )
        {
            if ( element is not { Namespace: XmlNamespaces.Ncx, Local: NavigationPoint or PageTarget or NavigationTarget }
                || element.Attributes.FirstOrDefault( attribute => attribute is { Local: PlayOrder, Namespace: "" } ) is not { } play
                || !BigInteger.TryParse( play.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var order ) || order <= 0 )
                continue;
            orders.Add( ( play, order ) );
            if ( element.Local == NavigationPoint && element.Start >= offset && ( next is null || order < next ) )
            {
                next = order;
            }
        }

        if ( next is null )
            return orders.Count == 0 ? BigInteger.Zero : orders.Max( item => item.Order ) + 1;
        foreach ( var ( attribute, order ) in orders )
        {
            if ( order >= next )
            {
                edits.Add( ( attribute.ValueStart, attribute.ValueLength, ( order + 1 ).ToString( CultureInfo.InvariantCulture ) ) );
            }
        }
        return next.Value;
    }
}
