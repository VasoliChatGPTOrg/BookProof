using Vipl.BookProof.EpubNavigation.Localization;
using System.Globalization;
using System.Numerics;
using System.Security;

namespace Vipl.BookProof.EpubNavigation;

/// <summary>Appends a spine entry to the legacy EPUB navigation file without rebuilding its existing lists.</summary>
public static class NcxContents
{
    private const string NavigationMap = "navMap", NavigationPoint = "navPoint", NavigationLabel = "navLabel";
    private const string Text = "text", Content = "content", PlayOrder = "playOrder", Source = "src";
    private const string IdStem = "bookproof-bibliography";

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
