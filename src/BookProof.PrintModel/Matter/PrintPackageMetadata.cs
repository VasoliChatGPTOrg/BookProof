using System.Globalization;
using System.Text.RegularExpressions;
using AngleSharp.Html.Parser;

namespace Vipl.BookProof.PrintModel;

/// <summary>
/// The output metadata a package document states (#457, #593), a book's own or one read from a file beside it (#701), so that both print
/// the same. Each field stands under the key of the setting that overrides it; one the document does not state is absent.
/// <list type="bullet">
/// <item>Title and publisher: the first of each Dublin Core element. Author: every <c>dc:creator</c>, in order. Tags: every <c>dc:subject</c>.</item>
/// <item>Language: the first <c>dc:language</c>, by its two-letter code where it has one.</item>
/// <item>Publication date: the <c>dc:date</c> of the event <c>publication</c>, or the first whose event is not another; not the one Calibre
/// writes where it knows none.</item>
/// <item>Description: the first <c>dc:description</c>, and the text of one written as HTML.</item>
/// <item>ISBN: the <c>dc:identifier</c> that names itself an ISBN, by a <c>urn:isbn:</c> value or an ISBN scheme.</item>
/// <item>Series and its index: <c>belongs-to-collection</c> and <c>group-position</c>, or Calibre's <c>calibre:series</c> and
/// <c>calibre:series_index</c>. An index needs a series.</item>
/// <item>Title sort: the <c>file-as</c> refinement of the first title, or Calibre's <c>calibre:title_sort</c>. Author sort:
/// the <c>file-as</c> of every creator (an EPUB 2 attribute or an EPUB 3 refinement), joined as Calibre joins them, and
/// only when every creator states one. Rating: Calibre's <c>calibre:rating</c>, which counts half stars, as stars; none is no rating.</item>
/// </list>
/// A producer has no place in a package document.
/// </summary>
internal static partial class PrintPackageMetadata
{
    private const string PublisherElement = "publisher", SubjectElement = "subject", DateElement = "date", DescriptionElement = "description", Collection = "belongs-to-collection", GroupPosition = "group-position";
    private const string IsbnUrn = "urn:isbn:", IsbnScheme = "isbn", ListSeparator = ", ";
    private const string FileAs = "file-as", Refines = "refines", IdAttribute = "id", ContentAttribute = "content", FragmentStart = "#";
    private const string EventAttribute = "event", PublicationEvent = "publication", CreationEvent = "creation", ModificationEvent = "modification";
    private const string CalibreSeries = "calibre:series", CalibreSeriesIndex = "calibre:series_index", CalibreTitleSort = "calibre:title_sort", CalibreRating = "calibre:rating";

    /// <summary>How Calibre joins the sort names of several authors, which a person reading the field recognizes.</summary>
    private const string AuthorSortSeparator = " & ";

    /// <summary>The length of a language code that may have a shorter form.</summary>
    private const int LongLanguageCode = 3;

    private const char SubtagSeparator = '-';

    /// <summary>Stands for the end of a block of a description until its white space is collapsed.</summary>
    private const char BlockEnd = '\u2029';

    /// <summary>Calibre's rating counts half stars, and gives none to a book without a rating.</summary>
    private const decimal HalfStars = 2;

    private const string Unrated = "0";

    /// <summary>The date Calibre gives a book whose publication date it does not know.</summary>
    private static readonly DateTimeOffset CalibreUnknownDate = new( 101, 1, 1, 0, 0, 0, TimeSpan.Zero );

    /// <summary>A tag or a character reference, which a text written as HTML has and a plain one has not.</summary>
    [ GeneratedRegex( "</?[A-Za-z][^<>]*>|&(?:#[0-9]+|#[xX][0-9A-Fa-f]+|[A-Za-z][A-Za-z0-9]*);" ) ]
    private static partial Regex HtmlSyntax();

    /// <summary>One attribute among those <see cref="MetadataItem.Attributes"/> lists by local name. Its value may hold the separator of the list.</summary>
    [ GeneratedRegex( @"(?:^|; )(?<name>[^=;\s]+)=(?<value>.*?)(?=; [^=;\s]+=|$)", RegexOptions.Singleline ) ]
    private static partial Regex ListedAttribute();

    /// <summary>The fields the metadata states, by the key of the setting that overrides each.</summary>
    public static ImmutableDictionary<string, string> Read( ImmutableArray<MetadataItem> metadata )
    {
        var fields = ImmutableDictionary.CreateBuilder<string, string>( StringComparer.Ordinal );
        State( PrintOutputMetadata.TitleKey, First( metadata, EpubElements.Title ) );
        State( PrintOutputMetadata.AuthorKey, string.Join( ListSeparator, All( metadata, EpubElements.Creator ) ) );
        State( PrintOutputMetadata.AuthorSortKey, AuthorSort( metadata ) );
        State( PrintOutputMetadata.TitleSortKey, TitleSort( metadata ) );
        State( PrintOutputMetadata.PublisherKey, First( metadata, PublisherElement ) );
        State( PrintOutputMetadata.LanguageKey, Language( metadata ) );
        State( PrintOutputMetadata.IsbnKey, Isbn( metadata ) );
        State( PrintOutputMetadata.SeriesKey, Refined( metadata, Collection ) is { Length: > 0 } collection ? collection : Calibre( metadata, CalibreSeries ) );
        if ( fields.ContainsKey( PrintOutputMetadata.SeriesKey ) )
        {
            State( PrintOutputMetadata.SeriesIndexKey, Refined( metadata, GroupPosition ) is { Length: > 0 } position ? position : CalibreNumber( metadata, CalibreSeriesIndex ) );
        }

        State( PrintOutputMetadata.TagsKey, string.Join( ListSeparator, All( metadata, SubjectElement ) ) );
        State( PrintOutputMetadata.DateKey, PublicationDate( metadata ) );
        State( PrintOutputMetadata.DescriptionKey, Text( First( metadata, DescriptionElement ) ) );
        var stars = CalibreNumber( metadata, CalibreRating, HalfStars );
        State( PrintOutputMetadata.RatingKey, stars == Unrated ? "" : stars );
        return fields.ToImmutable();

        void State( string key, string value )
        {
            if ( value.Length > 0 )
            {
                fields.Add( key, value );
            }
        }
    }

    /// <summary>The first value of a Dublin Core element, or empty.</summary>
    public static string First( ImmutableArray<MetadataItem> metadata, string name ) => All( metadata, name ).FirstOrDefault() ?? "";

    private static IEnumerable<string> All( ImmutableArray<MetadataItem> metadata, string name ) => metadata
        .Where( item => item.Name == name && item.Property is null )
        .Select( item => item.Value.Trim() )
        .Where( value => value.Length > 0 );

    private static string Refined( ImmutableArray<MetadataItem> metadata, string property ) => metadata.FirstOrDefault( item => item.Property == property )?.Value.Trim() ?? "";

    /// <summary>
    /// The first language. BCP 47 wants the two-letter code of a language that has one; the files Calibre keeps beside books give the
    /// three-letter one. The code for an undetermined language states none.
    /// </summary>
    private static string Language( ImmutableArray<MetadataItem> metadata )
    {
        var language = First( metadata, EpubElements.Language );
        if ( !PrintOutputMetadata.IsLanguage( language ) || language.Split( SubtagSeparator )[ 0 ] is not { Length: LongLanguageCode } code )
            return language;

        var shortest = ShortestLanguageCode( code );
        return shortest.Length == 0 ? "" : shortest + language[ code.Length .. ];
    }

    /// <summary>The two-letter form of a language code, empty for an undetermined language, or the code itself where the platform's cultures have no other.</summary>
    private static string ShortestLanguageCode( string code )
    {
        try
        {
            return CultureInfo.GetCultureInfo( code ).Name;
        }
        catch ( CultureNotFoundException )
        {
            return code;
        }
    }

    /// <summary>The publication date. OPF 2.0.1 (2.2.7) lets a <c>dc:date</c> name its event, and the date a file was made or changed is not when the book was published.</summary>
    private static string PublicationDate( ImmutableArray<MetadataItem> metadata ) => metadata
        .Where( item => item is { Name: DateElement, Property: null } && AttributeOf( item, EventAttribute ) is not ( CreationEvent or ModificationEvent ) )
        .OrderByDescending( item => AttributeOf( item, EventAttribute ) == PublicationEvent )
        .Select( item => item.Value.Trim() )
        .FirstOrDefault( date => date.Length > 0 && PrintPublicationDate.Parse( date )?.Moment != CalibreUnknownDate ) ?? "";

    /// <summary>The ISBN among the book's identifiers: the value after <c>urn:isbn:</c>, or the value of an identifier whose attributes name the ISBN scheme.</summary>
    private static string Isbn( ImmutableArray<MetadataItem> metadata )
    {
        foreach ( var identifier in metadata.Where( item => item is { Name: EpubElements.Identifier, Property: null } ) )
        {
            var value = identifier.Value.Trim();
            if ( value.StartsWith( IsbnUrn, StringComparison.OrdinalIgnoreCase ) )
                return value[ IsbnUrn.Length .. ];
            if ( identifier.Attributes.Contains( IsbnScheme, StringComparison.OrdinalIgnoreCase ) )
                return value;
        }

        return "";
    }

    /// <summary>The <c>file-as</c> of the first title, or Calibre's title sort.</summary>
    private static string TitleSort( ImmutableArray<MetadataItem> metadata )
    {
        var title = metadata.FirstOrDefault( item => item is { Name: EpubElements.Title, Property: null } );
        return ( title is null ? null : SortName( metadata, title ) ) ?? Calibre( metadata, CalibreTitleSort );
    }

    /// <summary>
    /// The <c>file-as</c> of every creator, joined; empty unless every creator states one. The files Calibre keeps beside books give each
    /// creator the joined sort names of all, which stand here once.
    /// </summary>
    private static string AuthorSort( ImmutableArray<MetadataItem> metadata )
    {
        var creators = metadata.Where( item => item is { Name: EpubElements.Creator, Property: null } && item.Value.Trim().Length > 0 ).ToArray();
        var sorted = creators.Select( creator => SortName( metadata, creator ) ).OfType<string>().ToArray();
        return creators.Length > 0 && sorted.Length == creators.Length ? string.Join( AuthorSortSeparator, sorted.Distinct( StringComparer.Ordinal ) ) : "";
    }

    /// <summary>The sort name of an element: its EPUB 2 <c>file-as</c> attribute or the EPUB 3 <c>file-as</c> refinement of its ID.</summary>
    private static string? SortName( ImmutableArray<MetadataItem> metadata, MetadataItem element )
    {
        if ( AttributeOf( element, FileAs ) is { Length: > 0 } attribute )
            return attribute;
        if ( AttributeOf( element, IdAttribute ) is not { Length: > 0 } id )
            return null;
        return metadata.FirstOrDefault( item => item.Property == FileAs && AttributeOf( item, Refines ) == FragmentStart + id )?.Value.Trim() is { Length: > 0 } refined ? refined : null;
    }

    /// <summary>The text of a description. Calibre and many publishers write one as HTML, whose tags a PDF field and the metadata page would show.</summary>
    private static string Text( string description )
    {
        if ( !HtmlSyntax().IsMatch( description ) || new HtmlParser().ParseDocument( description ).Body is not { } body )
            return description;

        foreach ( var block in body.QuerySelectorAll( "*" ).Where( element => element.LocalName == HtmlTags.LineBreak || HtmlGrammar.ProjectionBlocks.Contains( element.LocalName ) ) )
        {
            block.Before( body.Owner!.CreateTextNode( BlockEnd.ToString() ) );
            block.After( body.Owner!.CreateTextNode( BlockEnd.ToString() ) );
        }

        var blocks = body.TextContent.Split( BlockEnd ).Select( text => string.Join( ' ', text.Split( ( char[]? ) null, StringSplitOptions.RemoveEmptyEntries ) ) );
        return string.Join( '\n', blocks.Where( text => text.Length > 0 ) );
    }

    /// <summary>A number of Calibre's divided by a scale, in its shortest form; empty where the metadata states none.</summary>
    private static string CalibreNumber( ImmutableArray<MetadataItem> metadata, string name, decimal scale = 1 ) =>
        decimal.TryParse( Calibre( metadata, name ), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var number )
            ? ( number / scale ).ToString( "0.##", CultureInfo.InvariantCulture )
            : "";

    /// <summary>What Calibre states under a name: the content of a <c>meta name="…"</c>, or in an EPUB 3 package the text of a <c>meta property="…"</c>. Otherwise empty.</summary>
    private static string Calibre( ImmutableArray<MetadataItem> metadata, string name ) =>
        metadata.FirstOrDefault( item => item.Name == EpubElements.Meta && item.Property == name ) is { } meta ? ( AttributeOf( meta, ContentAttribute ) ?? meta.Value ).Trim() : "";

    private static string? AttributeOf( MetadataItem item, string name ) => ListedAttribute()
        .Matches( item.Attributes )
        .FirstOrDefault( attribute => attribute.Groups[ "name" ].Value == name )?.Groups[ "value" ].Value;
}
