using System.Globalization;
using System.Xml.Linq;

namespace Vipl.BookProof.Core;

/// <summary>
/// Where the output metadata of a print goes in its PDF beside the document information (#593). The document information
/// holds the title, author, description and tags, and the catalog the language (#457); everything else has a place only
/// in the PDF's XMP metadata:
/// <list type="bullet">
/// <item>Dublin Core: publisher, language, ISBN (as a <c>urn:isbn:</c> identifier), publication date, tags and the book's licence.</item>
/// <item>XMP basic: the rating in stars, <c>xmp:Rating</c>.</item>
/// <item>Calibre's schema, which readers of e-book libraries know: series with its index, title sort and author sort.</item>
/// </list>
/// A PDF that states XMP metadata must state a creation date, which is the publication date; the same book and profile
/// still give the same bytes. A plain PDF of an output without a publication date has no XMP metadata, so as not to state
/// a date nobody gave it, and the fields only XMP would carry are reported as not written. PDF/A must carry XMP metadata
/// and dates such an output <see cref="UndatedCreation"/>; it allows only the schemas it declares, so Calibre's fields are
/// reported as not written there.
/// </summary>
public sealed record PrintPdfMetadata( DateTimeOffset? CreationDate, XElement? Xmp, ImmutableArray<string> NotWrittenUndated, ImmutableArray<string> NotWrittenInPdfA )
{
    /// <summary>The creation date of a PDF/A file whose output states no publication date: a PDF/A file must state one, and the clock would make every print differ.</summary>
    public static readonly DateTimeOffset UndatedCreation = DateTimeOffset.UnixEpoch;

    private static readonly XNamespace Rdf = "http://www.w3.org/1999/02/22-rdf-syntax-ns#";
    private static readonly XNamespace DublinCore = XmlNamespaces.DublinCore;
    private static readonly XNamespace XmpBasic = "http://ns.adobe.com/xap/1.0/";
    private static readonly XNamespace Calibre = "http://calibre-ebook.com/xmp-namespace";
    private static readonly XNamespace CalibreSeriesIndex = "http://calibre-ebook.com/xmp-namespace-series-index";

    private const string IsbnUrn = "urn:isbn:", TagSeparator = ",", DefaultLanguage = "x-default";

    /// <summary>How a field without a setting of its own, the licence, is named among the fields not written.</summary>
    private const string DublinCorePrefix = XmlNamespaces.DublinCorePrefix + ":";

    /// <summary>The PDF metadata of an output, for a PDF/A file or a plain one.</summary>
    public static PrintPdfMetadata Map( PrintOutputMetadata metadata, bool pdfA )
    {
        ArgumentNullException.ThrowIfNull( metadata );
        var stars = metadata.Stars;
        ( string Key, bool Stated )[] xmpOnly =
        [
            ( PrintOutputMetadata.PublisherKey, metadata.Publisher.Length > 0 ),
            ( PrintOutputMetadata.IsbnKey, metadata.Isbn.Length > 0 ),
            ( PrintOutputMetadata.SeriesKey, metadata.Series.Length > 0 ),
            ( PrintOutputMetadata.SeriesIndexKey, metadata.Series.Length > 0 && metadata.SeriesIndex.Length > 0 ),
            ( PrintOutputMetadata.TitleSortKey, metadata.TitleSort.Length > 0 ),
            ( PrintOutputMetadata.AuthorSortKey, metadata.AuthorSort.Length > 0 ),
            ( PrintOutputMetadata.RatingKey, stars is not null ),
            ( DublinCorePrefix + PrintOutputMetadata.RightsElement, metadata.Rights.Length > 0 )
        ];
        string[] calibre = [ PrintOutputMetadata.SeriesKey, PrintOutputMetadata.SeriesIndexKey, PrintOutputMetadata.TitleSortKey, PrintOutputMetadata.AuthorSortKey ];
        var stated = xmpOnly.Where( field => field.Stated ).Select( field => field.Key ).ToImmutableArray();
        if ( metadata.Published is not { } published && !pdfA )
            return new( null, null, stated, [] );

        var description = new XElement( Rdf + "Description",
            new XAttribute( Rdf + "about", "" ),
            new XAttribute( XNamespace.Xmlns + XmlNamespaces.DublinCorePrefix, DublinCore ),
            new XAttribute( XNamespace.Xmlns + "xmp", XmpBasic ) );
        Container( "publisher", "Bag", metadata.Publisher );
        Container( "language", "Bag", metadata.Language );
        if ( metadata.Isbn.Length > 0 )
        {
            description.Add( new XElement( DublinCore + "identifier", IsbnUrn + metadata.Isbn ) );
        }

        Container( "date", "Seq", metadata.Published?.Xmp ?? "" );
        Container( "subject", "Bag", [ .. metadata.Tags.Split( TagSeparator, StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries ) ] );
        if ( metadata.Rights.Length > 0 )
        {
            description.Add( new XElement( DublinCore + "rights",
                new XElement( Rdf + "Alt", new XElement( Rdf + "li", new XAttribute( XNamespace.Xml + "lang", DefaultLanguage ), metadata.Rights ) ) ) );
        }

        if ( stars is { } rating )
        {
            description.Add( new XElement( XmpBasic + "Rating", rating.ToString( CultureInfo.InvariantCulture ) ) );
        }

        if ( !pdfA )
        {
            AddCalibre( description, metadata );
        }

        return new( metadata.Published?.Moment ?? UndatedCreation, description.HasElements ? description : null, [], pdfA ? [ .. stated.Intersect( calibre, StringComparer.Ordinal ) ] : [] );

        void Container( string property, string kind, params string[] values )
        {
            var items = values.Where( value => value.Length > 0 ).Select( value => new XElement( Rdf + "li", value ) ).ToArray();
            if ( items.Length > 0 )
            {
                description.Add( new XElement( DublinCore + property, new XElement( Rdf + kind, items ) ) );
            }
        }
    }

    /// <summary>Calibre's series, with its index where stated, and the sort forms of the title and the authors.</summary>
    private static void AddCalibre( XElement description, PrintOutputMetadata metadata )
    {
        if ( metadata.Series.Length == 0 && metadata.TitleSort.Length == 0 && metadata.AuthorSort.Length == 0 )
            return;
        description.Add( new XAttribute( XNamespace.Xmlns + "calibre", Calibre ), new XAttribute( XNamespace.Xmlns + "calibreSI", CalibreSeriesIndex ) );
        if ( metadata.Series.Length > 0 )
        {
            var series = new XElement( Calibre + "series", new XAttribute( Rdf + "parseType", "Resource" ), new XElement( Rdf + "value", metadata.Series ) );
            if ( metadata.SeriesIndex.Length > 0 )
            {
                series.Add( new XElement( CalibreSeriesIndex + "series_index", metadata.SeriesIndex ) );
            }

            description.Add( series );
        }

        if ( metadata.TitleSort.Length > 0 )
        {
            description.Add( new XElement( Calibre + "title_sort", metadata.TitleSort ) );
        }

        if ( metadata.AuthorSort.Length > 0 )
        {
            description.Add( new XElement( Calibre + "author_sort", metadata.AuthorSort ) );
        }
    }
}
