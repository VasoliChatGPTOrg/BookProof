using System.Globalization;
using System.Text.RegularExpressions;

namespace Vipl.BookProof.PrintModel;

/// <summary>
/// The metadata of a print output (#457, #593): each field is what the profile states for it, or else what the book's own
/// metadata holds. An override exists only in the output; the book's metadata is read and never written, and is edited
/// in the Publishing editor. An empty field is one neither states.
/// <list type="bullet">
/// <item>Title: the first <c>dc:title</c>, or the book's name. Author: every <c>dc:creator</c>, in order.</item>
/// <item>Publisher, language, publication date and description: the first of each Dublin Core element.</item>
/// <item>ISBN: the <c>dc:identifier</c> that names itself an ISBN, by a <c>urn:isbn:</c> value or an ISBN scheme.</item>
/// <item>Series and its index: <c>belongs-to-collection</c> and <c>group-position</c>. Tags: every <c>dc:subject</c>.</item>
/// <item>Title sort: the <c>file-as</c> refinement of the first title, or Calibre's <c>calibre:title_sort</c>. Author sort:
/// the <c>file-as</c> of every creator (an EPUB 2 attribute or an EPUB 3 refinement), joined as Calibre joins them, and
/// only when every creator states one. Rating: Calibre's <c>calibre:rating</c>, which counts half stars, as stars.</item>
/// <item>Rights: the first <c>dc:rights</c>, the book's licence, which no setting overrides; the output carries it as the book states it.</item>
/// <item>Producer has no place in the book's metadata; it is what the profile states.</item>
/// </list>
/// A language override that is no language tag takes no part and <see cref="LanguageNotValid"/> reports it. A publication
/// date that is no date and a rating that is no number of stars from 0 to 5 are kept as text for the title page but stated
/// in no PDF field; <see cref="PublicationDateNotValid"/> and <see cref="RatingNotValid"/> report them.
/// </summary>
public sealed partial record PrintOutputMetadata( string Title,
    string Author,
    string Publisher,
    string Language,
    string Isbn,
    string Series,
    string SeriesIndex,
    string Tags,
    string PublicationDate,
    string Producer,
    string Description,
    ImmutableArray<string> Overridden,
    bool LanguageNotValid )
{
    public const string TitleKey = "metaTitle", AuthorKey = "metaAuthor", PublisherKey = "metaPublisher", LanguageKey = "metaLanguage", IsbnKey = "metaISBN", SeriesKey = "metaSeries";
    public const string SeriesIndexKey = "metaSeriesIndex", TagsKey = "metaTags", DateKey = "metaPublicationDate", ProducerKey = "metaProducer", DescriptionKey = "metaDescription";
    public const string TitleSortKey = "metaTitleSort", AuthorSortKey = "metaAuthorSort", RatingKey = "metaRating";

    /// <summary>The Dublin Core element of the book's licence, which names the field where no setting does.</summary>
    public const string RightsElement = "rights";

    private const string PublisherElement = "publisher", SubjectElement = "subject", DateElement = "date", DescriptionElement = "description", Collection = "belongs-to-collection", GroupPosition = "group-position";
    private const string IsbnUrn = "urn:isbn:", IsbnScheme = "isbn", ListSeparator = ", ";
    private const string FileAs = "file-as", Refines = "refines", IdAttribute = "id", ContentAttribute = "content", FragmentStart = "#";
    private const string CalibreTitleSort = "calibre:title_sort", CalibreRating = "calibre:rating";

    /// <summary>The Serbian language subtag, its two script tags and the region whose likely script is Latin (#689).</summary>
    private const string SerbianLanguage = "sr", SerbianLatin = "sr-Latn", SerbianCyrillic = "sr-Cyrl", Montenegro = "ME", SubtagSeparator = "-";

    /// <summary>The length of a script subtag, which tells it from a region or variant subtag.</summary>
    private const int ScriptSubtagLength = 4;

    /// <summary>How Calibre joins the sort names of several authors, which a person reading the field recognizes.</summary>
    public const string AuthorSortSeparator = " & ";

    /// <summary>The separator between the name and the value of one attribute in <see cref="MetadataItem.Attributes"/>, and between attributes.</summary>
    private const string AttributeSeparator = "; ", AttributeAssignment = "=";

    /// <summary>The most stars a rating gives, as XMP's <c>xmp:Rating</c> counts them; Calibre counts half stars, twice as many.</summary>
    public const decimal MaximumRating = 5, CalibreRatingScale = 2;

    /// <summary>The settings read here, by key.</summary>
    public static ImmutableArray<string> SettingKeys { get; } =
    [
        TitleKey, AuthorKey, AuthorSortKey, TitleSortKey, PublisherKey, LanguageKey, IsbnKey, SeriesKey, SeriesIndexKey, TagsKey, DateKey, ProducerKey, DescriptionKey,
        RatingKey
    ];

    /// <summary>A language tag as BCP 47 writes one: a language of two to eight letters and further subtags of letters and digits.</summary>
    [ GeneratedRegex( "^[A-Za-z]{2,8}(?:-[A-Za-z0-9]{1,8})*$" ) ]
    private static partial Regex LanguageTag();

    /// <summary>The sort form of the title, or empty where neither the profile nor the book states one (#593).</summary>
    public string TitleSort { get; init; } = "";

    /// <summary>The sort form of the authors, or empty where neither the profile nor the book states one for every author (#593).</summary>
    public string AuthorSort { get; init; } = "";

    /// <summary>The book's licence or rights statement as it states it, or empty (#593).</summary>
    public string Rights { get; init; } = "";

    /// <summary>The rating in stars from 0 to 5 as the profile or the book states it, or empty (#593).</summary>
    public string Rating { get; init; } = "";

    /// <summary>The publication date as a date, or null where none is stated or the stated one is no date (#593).</summary>
    public PrintPublicationDate? Published { get; init; }

    /// <summary>The publication date is stated but is no date; no PDF field states it.</summary>
    public bool PublicationDateNotValid { get; init; }

    /// <summary>The rating is stated but is no number of stars from 0 to <see cref="MaximumRating"/>; no PDF field states it.</summary>
    public bool RatingNotValid { get; init; }

    /// <summary>The rating as a number of stars, or null where none is stated or the stated one is no rating.</summary>
    public decimal? Stars => !RatingNotValid && decimal.TryParse( Rating, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var stars ) ? stars : null;

    /// <summary>The output metadata of a profile for a book with the given metadata and name.</summary>
    public static PrintOutputMetadata Read( PrintProfile profile, ImmutableArray<MetadataItem> metadata, string bookName )
    {
        ArgumentNullException.ThrowIfNull( profile );
        ArgumentNullException.ThrowIfNull( bookName );
        var overridden = ImmutableArray.CreateBuilder<string>();

        var bookLanguage = First( EpubElements.Language );
        var statedLanguage = PrintProfiles.Value( profile, LanguageKey ).Text.Trim();
        var languageValid = statedLanguage.Length == 0 || LanguageTag().IsMatch( statedLanguage );
        var title = Field( TitleKey, First( EpubElements.Title ) is { Length: > 0 } stated ? stated : bookName );
        var author = Field( AuthorKey, string.Join( ListSeparator, All( EpubElements.Creator ) ) );
        var authorSort = Field( AuthorSortKey, BookAuthorSort( metadata ) );
        var titleSort = Field( TitleSortKey, BookTitleSort( metadata ) );
        var publisher = Field( PublisherKey, First( PublisherElement ) );
        var language = languageValid ? Field( LanguageKey, bookLanguage ) : bookLanguage;
        var isbn = Field( IsbnKey, BookIsbn( metadata ) );
        var series = Field( SeriesKey, Refined( Collection ) );
        var seriesIndex = Field( SeriesIndexKey, Refined( GroupPosition ) );
        var tags = Field( TagsKey, string.Join( ListSeparator, All( SubjectElement ) ) );
        var date = Field( DateKey, First( DateElement ) );
        var producer = Field( ProducerKey, "" );
        var description = Field( DescriptionKey, First( DescriptionElement ) );
        var rating = Field( RatingKey, BookRating( metadata ) );
        var published = PrintPublicationDate.Parse( date );
        return new( title, author, publisher, language, isbn, series, seriesIndex, tags, date, producer, description, overridden.ToImmutable(), !languageValid )
        {
            TitleSort = titleSort,
            AuthorSort = authorSort,
            Rating = rating,
            Rights = First( RightsElement ),
            Published = published,
            PublicationDateNotValid = date.Length > 0 && published is null,
            RatingNotValid = rating.Length > 0 && !IsRating( rating )
        };

        string Field( string key, string inherited )
        {
            var value = PrintProfiles.Value( profile, key ).Text.Trim();
            if ( value.Length == 0 )
                return inherited;
            overridden.Add( key );
            return value;
        }

        IEnumerable<string> All( string name ) => metadata
            .Where( item => item.Name == name && item.Property is null )
            .Select( item => item.Value.Trim() )
            .Where( value => value.Length > 0 );

        string First( string name ) => All( name ).FirstOrDefault() ?? "";

        string Refined( string property ) => metadata.FirstOrDefault( item => item.Property == property )?.Value.Trim() ?? "";
    }

    /// <summary>
    /// The culture of an output language tag (#689), whose catalog texts the generated matter prints: a Serbian tag without a
    /// script takes the script CLDR's likely subtags give it, Latin in Montenegro and Cyrillic otherwise, so that its
    /// headings and labels are in one script. A blank tag, or one that names no culture, is the invariant culture.
    /// </summary>
    public static CultureInfo Culture( string? language )
    {
        if ( string.IsNullOrWhiteSpace( language ) )
            return CultureInfo.InvariantCulture;

        try
        {
            var culture = CultureInfo.GetCultureInfo( language.Trim() );
            return culture.TwoLetterISOLanguageName == SerbianLanguage && !HasScript( culture.Name ) ? CultureInfo.GetCultureInfo( LikelySerbianScript( culture.Name ) ) : culture;
        }
        catch ( CultureNotFoundException )
        {
            return CultureInfo.InvariantCulture;
        }
    }

    private static bool HasScript( string name ) => name.Split( SubtagSeparator ).Skip( 1 ).Any( part => part.Length == ScriptSubtagLength );

    private static string LikelySerbianScript( string name ) => name.Split( SubtagSeparator ).Skip( 1 ).Contains( Montenegro, StringComparer.OrdinalIgnoreCase ) ? SerbianLatin : SerbianCyrillic;

    /// <summary>Whether a text is a number of stars from 0 to <see cref="MaximumRating"/>, written with digits and a decimal point.</summary>
    public static bool IsRating( string text ) =>
        decimal.TryParse( text.Trim(), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var stars ) && stars <= MaximumRating;

    /// <summary>The ISBN among the book's identifiers: the value after <c>urn:isbn:</c>, or the value of an identifier whose attributes name the ISBN scheme.</summary>
    private static string BookIsbn( ImmutableArray<MetadataItem> metadata )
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
    private static string BookTitleSort( ImmutableArray<MetadataItem> metadata )
    {
        var title = metadata.FirstOrDefault( item => item is { Name: EpubElements.Title, Property: null } );
        return ( title is null ? null : SortName( metadata, title ) ) ?? Calibre( metadata, CalibreTitleSort );
    }

    /// <summary>The <c>file-as</c> of every creator, joined; empty unless every creator states one.</summary>
    private static string BookAuthorSort( ImmutableArray<MetadataItem> metadata )
    {
        var creators = metadata.Where( item => item is { Name: EpubElements.Creator, Property: null } && item.Value.Trim().Length > 0 ).ToArray();
        var sorted = creators.Select( creator => SortName( metadata, creator ) ).OfType<string>().ToArray();
        return creators.Length > 0 && sorted.Length == creators.Length ? string.Join( AuthorSortSeparator, sorted ) : "";
    }

    /// <summary>Calibre's rating, which counts half stars, as stars; empty when the book states none or no number.</summary>
    private static string BookRating( ImmutableArray<MetadataItem> metadata ) =>
        decimal.TryParse( Calibre( metadata, CalibreRating ), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var halfStars )
            ? ( halfStars / CalibreRatingScale ).ToString( "0.#", CultureInfo.InvariantCulture )
            : "";

    /// <summary>The sort name of an element: its EPUB 2 <c>file-as</c> attribute or the EPUB 3 <c>file-as</c> refinement of its ID.</summary>
    private static string? SortName( ImmutableArray<MetadataItem> metadata, MetadataItem element )
    {
        if ( AttributeOf( element, FileAs ) is { Length: > 0 } attribute )
            return attribute;
        if ( AttributeOf( element, IdAttribute ) is not { Length: > 0 } id )
            return null;
        return metadata.FirstOrDefault( item => item.Property == FileAs && AttributeOf( item, Refines ) == FragmentStart + id )?.Value.Trim() is { Length: > 0 } refined ? refined : null;
    }

    /// <summary>The content of a Calibre <c>meta name="…"</c> entry, or empty.</summary>
    private static string Calibre( ImmutableArray<MetadataItem> metadata, string name ) =>
        metadata.FirstOrDefault( item => item.Name == EpubElements.Meta && item.Property == name ) is { } meta ? AttributeOf( meta, ContentAttribute )?.Trim() ?? "" : "";

    /// <summary>The value of one attribute among those <see cref="MetadataItem.Attributes"/> lists by local name, or null.</summary>
    private static string? AttributeOf( MetadataItem item, string name ) => item.Attributes
        .Split( AttributeSeparator, StringSplitOptions.RemoveEmptyEntries )
        .Select( pair => pair.Split( AttributeAssignment, 2 ) )
        .FirstOrDefault( pair => pair.Length == 2 && pair[ 0 ] == name )?[ 1 ];
}

/// <summary>
/// A publication date as a book or a profile writes one (#593): a year, a year and month, a day, or a moment with its
/// offset. <see cref="Xmp"/> is the same date at the same precision as XMP writes dates, and <see cref="Moment"/> its start
/// in UTC, which a PDF states as its creation date.
/// </summary>
public readonly record struct PrintPublicationDate( DateTimeOffset Moment, string Xmp )
{
    private static readonly string[] PartialFormats = [ "yyyy", "yyyy-MM", "yyyy-MM-dd" ];

    /// <summary>The XMP form of a moment: the date, the time to the second and the offset.</summary>
    private const string MomentFormat = "yyyy-MM-ddTHH:mm:sszzz";

    /// <summary>The date a text states, or null for an empty text or one that is no date.</summary>
    public static PrintPublicationDate? Parse( string text )
    {
        var trimmed = text.Trim();
        if ( trimmed.Length == 0 )
            return null;
        if ( DateTime.TryParseExact( trimmed, PartialFormats, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var day ) )
            return new( new( day, TimeSpan.Zero ), trimmed );
        if ( trimmed.Contains( 'T' ) && DateTimeOffset.TryParse( trimmed, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var moment ) )
            return new( moment, moment.ToString( MomentFormat, CultureInfo.InvariantCulture ) );
        return null;
    }
}
