using System.Globalization;
using System.Text.RegularExpressions;

namespace Vipl.BookProof.PrintModel;

/// <summary>
/// The metadata of a print output (#457, #593): each field is what the profile states for it, or else what the book's own
/// metadata holds, as <see cref="PrintPackageMetadata"/> reads it. An override exists only in the output; the book's metadata
/// is read and never written, and is edited in the Publishing editor. An empty field is one neither states. A book without a
/// title has its name for one. The first <c>dc:rights</c> is the book's licence, which no setting overrides; the output
/// carries it as the book states it.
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
    public const string SeriesIndexKey = "metaSeriesIndex", TagsKey = "metaTags", DateKey = "metaPublicationDate", DescriptionKey = "metaDescription";
    private const string ProducerKey = "metaProducer";
    public const string TitleSortKey = "metaTitleSort", AuthorSortKey = "metaAuthorSort", RatingKey = "metaRating";

    /// <summary>The Dublin Core element of the book's licence, which names the field where no setting does.</summary>
    public const string RightsElement = "rights";

    /// <summary>The Serbian language subtag, its two script tags and the region whose likely script is Latin (#689).</summary>
    private const string SerbianLanguage = "sr", SerbianLatin = "sr-Latn", SerbianCyrillic = "sr-Cyrl", Montenegro = "ME", SubtagSeparator = "-";

    /// <summary>The length of a script subtag, which tells it from a region or variant subtag.</summary>
    private const int ScriptSubtagLength = 4;

    /// <summary>The most stars a rating gives, as XMP's <c>xmp:Rating</c> counts them.</summary>
    public const decimal MaximumRating = 5;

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
    public string TitleSort { get; private init; } = "";

    /// <summary>The sort form of the authors, or empty where neither the profile nor the book states one for every author (#593).</summary>
    public string AuthorSort { get; private init; } = "";

    /// <summary>The book's licence or rights statement as it states it, or empty (#593).</summary>
    public string Rights { get; init; } = "";

    /// <summary>The rating in stars from 0 to 5 as the profile or the book states it, or empty (#593).</summary>
    public string Rating { get; private init; } = "";

    /// <summary>The publication date as a date, or null where none is stated or the stated one is no date (#593).</summary>
    public PrintPublicationDate? Published { get; private init; }

    /// <summary>The publication date is stated but is no date; no PDF field states it.</summary>
    public bool PublicationDateNotValid { get; private init; }

    /// <summary>The rating is stated but is no number of stars from 0 to <see cref="MaximumRating"/>; no PDF field states it.</summary>
    public bool RatingNotValid { get; private init; }

    /// <summary>The rating as a number of stars, or null where none is stated or the stated one is no rating.</summary>
    public decimal? Stars => !RatingNotValid && decimal.TryParse( Rating, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var stars ) ? stars : null;

    public bool Equals( PrintOutputMetadata? other ) =>
        other is not null && Title == other.Title && Author == other.Author && Publisher == other.Publisher
        && Language == other.Language && Isbn == other.Isbn && Series == other.Series && SeriesIndex == other.SeriesIndex
        && Tags == other.Tags && PublicationDate == other.PublicationDate && Producer == other.Producer && Description == other.Description
        && TitleSort == other.TitleSort && AuthorSort == other.AuthorSort && Rights == other.Rights && Rating == other.Rating
        && Published == other.Published && LanguageNotValid == other.LanguageNotValid && PublicationDateNotValid == other.PublicationDateNotValid
        && RatingNotValid == other.RatingNotValid && ContentEquality.Same( Overridden, other.Overridden );

    public override int GetHashCode() =>
        HashCode.Combine( Title, Author, Publisher, Language, Isbn, PublicationDate, Rating, ContentEquality.Hash( Overridden ) );

    /// <summary>The output metadata of a profile for a book with the given metadata and name.</summary>
    public static PrintOutputMetadata Read( PrintProfile profile, ImmutableArray<MetadataItem> metadata, string bookName )
    {
        ArgumentNullException.ThrowIfNull( profile );
        ArgumentNullException.ThrowIfNull( bookName );
        var overridden = ImmutableArray.CreateBuilder<string>();
        var book = PrintPackageMetadata.Read( metadata );

        var statedLanguage = PrintProfiles.Value( profile, LanguageKey ).Text.Trim();
        var languageValid = statedLanguage.Length == 0 || IsLanguage( statedLanguage );
        var title = Field( TitleKey, bookName );
        var author = Field( AuthorKey );
        var authorSort = Field( AuthorSortKey );
        var titleSort = Field( TitleSortKey );
        var publisher = Field( PublisherKey );
        var language = languageValid ? Field( LanguageKey ) : book.GetValueOrDefault( LanguageKey, "" );
        var isbn = Field( IsbnKey );
        var series = Field( SeriesKey );
        var seriesIndex = Field( SeriesIndexKey );
        var tags = Field( TagsKey );
        var date = Field( DateKey );
        var producer = Field( ProducerKey );
        var description = Field( DescriptionKey );
        var rating = Field( RatingKey );
        var published = PrintPublicationDate.Parse( date );
        return new( title, author, publisher, language, isbn, series, seriesIndex, tags, date, producer, description, overridden.ToImmutable(), !languageValid )
        {
            TitleSort = titleSort,
            AuthorSort = authorSort,
            Rating = rating,
            Rights = PrintPackageMetadata.First( metadata, RightsElement ),
            Published = published,
            PublicationDateNotValid = date.Length > 0 && published is null,
            RatingNotValid = rating.Length > 0 && !IsRating( rating )
        };

        string Field( string key, string otherwise = "" )
        {
            var value = PrintProfiles.Value( profile, key ).Text.Trim();
            if ( value.Length == 0 )
                return book.GetValueOrDefault( key, otherwise );
            overridden.Add( key );
            return value;
        }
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

    /// <summary>Whether a text is a language tag, the only kind of language an output states.</summary>
    internal static bool IsLanguage( string text ) => LanguageTag().IsMatch( text );

    /// <summary>Whether a text is a number of stars from 0 to <see cref="MaximumRating"/>, written with digits and a decimal point.</summary>
    public static bool IsRating( string text ) =>
        decimal.TryParse( text.Trim(), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var stars ) && stars <= MaximumRating;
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
