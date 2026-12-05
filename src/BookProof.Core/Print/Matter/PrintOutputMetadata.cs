using System.Text.RegularExpressions;

namespace Vipl.BookProof.Core;

/// <summary>
/// The metadata of a print output (#457): each field is what the profile states for it, or else what the book's own
/// metadata holds. An override exists only in the output; the book's metadata is read and never written, and is edited
/// in the Publishing editor. An empty field is one neither states.
/// <list type="bullet">
/// <item>Title: the first <c>dc:title</c>, or the book's name. Author: every <c>dc:creator</c>, in order.</item>
/// <item>Publisher, language, publication date and description: the first of each Dublin Core element.</item>
/// <item>ISBN: the <c>dc:identifier</c> that names itself an ISBN, by a <c>urn:isbn:</c> value or an ISBN scheme.</item>
/// <item>Series and its index: <c>belongs-to-collection</c> and <c>group-position</c>. Tags: every <c>dc:subject</c>.</item>
/// <item>Sort names, producer and rating have no place in the book's metadata that is read here; they are what the profile states.</item>
/// </list>
/// A language override that is no language tag takes no part and <see cref="LanguageNotValid"/> reports it.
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
    private const string TitleKey = "metaTitle", AuthorKey = "metaAuthor", PublisherKey = "metaPublisher", LanguageKey = "metaLanguage", IsbnKey = "metaISBN", SeriesKey = "metaSeries";
    private const string SeriesIndexKey = "metaSeriesIndex", TagsKey = "metaTags", DateKey = "metaPublicationDate", ProducerKey = "metaProducer", DescriptionKey = "metaDescription";

    private const string PublisherElement = "publisher", SubjectElement = "subject", DateElement = "date", DescriptionElement = "description", Collection = "belongs-to-collection", GroupPosition = "group-position";
    private const string IsbnUrn = "urn:isbn:", IsbnScheme = "isbn", ListSeparator = ", ";

    /// <summary>The settings read here, by key.</summary>
    public static ImmutableArray<string> SettingKeys { get; } =
        [ TitleKey, AuthorKey, PublisherKey, LanguageKey, IsbnKey, SeriesKey, SeriesIndexKey, TagsKey, DateKey, ProducerKey, DescriptionKey ];

    /// <summary>A language tag as BCP 47 writes one: a language of two to eight letters and further subtags of letters and digits.</summary>
    [ GeneratedRegex( "^[A-Za-z]{2,8}(?:-[A-Za-z0-9]{1,8})*$" ) ]
    private static partial Regex LanguageTag();

    /// <summary>The output metadata of a profile for a book with the given metadata and name.</summary>
    public static PrintOutputMetadata Read( PrintProfile profile, ImmutableArray<MetadataItem> metadata, string bookName )
    {
        ArgumentNullException.ThrowIfNull( profile );
        ArgumentNullException.ThrowIfNull( bookName );
        var overridden = ImmutableArray.CreateBuilder<string>();

        string Field( string key, string inherited )
        {
            var stated = PrintProfiles.Value( profile, key ).Text.Trim();
            if ( stated.Length == 0 )
                return inherited;
            overridden.Add( key );
            return stated;
        }

        IEnumerable<string> All( string name ) => metadata
            .Where( item => item.Name == name && item.Property is null )
            .Select( item => item.Value.Trim() )
            .Where( value => value.Length > 0 );

        string First( string name ) => All( name ).FirstOrDefault() ?? "";

        string Refined( string property ) => metadata.FirstOrDefault( item => item.Property == property )?.Value.Trim() ?? "";

        var bookLanguage = First( EpubElements.Language );
        var statedLanguage = PrintProfiles.Value( profile, LanguageKey ).Text.Trim();
        var languageValid = statedLanguage.Length == 0 || LanguageTag().IsMatch( statedLanguage );
        var title = Field( TitleKey, First( EpubElements.Title ) is { Length: > 0 } stated ? stated : bookName );
        var author = Field( AuthorKey, string.Join( ListSeparator, All( EpubElements.Creator ) ) );
        var publisher = Field( PublisherKey, First( PublisherElement ) );
        var language = languageValid ? Field( LanguageKey, bookLanguage ) : bookLanguage;
        return new( title,
            author,
            publisher,
            language,
            Field( IsbnKey, BookIsbn( metadata ) ),
            Field( SeriesKey, Refined( Collection ) ),
            Field( SeriesIndexKey, Refined( GroupPosition ) ),
            Field( TagsKey, string.Join( ListSeparator, All( SubjectElement ) ) ),
            Field( DateKey, First( DateElement ) ),
            Field( ProducerKey, "" ),
            Field( DescriptionKey, First( DescriptionElement ) ),
            overridden.ToImmutable(),
            !languageValid );
    }

    /// <summary>The ISBN among the book's identifiers: the value after <c>urn:isbn:</c>, or the value of an identifier whose attributes name the ISBN scheme.</summary>
    private static string BookIsbn( ImmutableArray<MetadataItem> metadata )
    {
        foreach ( var identifier in metadata.Where( item => item.Name == EpubElements.Identifier && item.Property is null ) )
        {
            var value = identifier.Value.Trim();
            if ( value.StartsWith( IsbnUrn, StringComparison.OrdinalIgnoreCase ) )
                return value[ IsbnUrn.Length .. ];
            if ( identifier.Attributes.Contains( IsbnScheme, StringComparison.OrdinalIgnoreCase ) )
                return value;
        }

        return "";
    }
}
