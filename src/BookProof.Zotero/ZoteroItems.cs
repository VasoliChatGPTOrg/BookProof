using System.Globalization;
using System.Text.Json;
using Vipl.BookProof.Zotero.Localization;
using static Vipl.BookProof.References.JsonFields;

namespace Vipl.BookProof.Zotero;

/// <summary>Reads the JSON the Zotero API returns, desktop or web, into provider-independent records.</summary>
internal static class ZoteroItems
{
    private const string Provider = "zotero";
    private const string UserLibrary = "user";
    private const string GroupLibrary = "group";

    /// <summary>Zotero item types that name the same kind of work differently from CSL; other types keep their name.</summary>
    private static readonly Dictionary<string, string> CslTypes = new( StringComparer.Ordinal )
    {
        [ "bookSection" ] = "chapter",
        [ "journalArticle" ] = "article-journal",
        [ "magazineArticle" ] = "article-magazine",
        [ "newspaperArticle" ] = "article-newspaper",
        [ "conferencePaper" ] = "paper-conference",
        [ "encyclopediaArticle" ] = "entry-encyclopedia",
        [ "dictionaryEntry" ] = "entry-dictionary",
        [ "blogPost" ] = "post-weblog",
        [ "forumPost" ] = "post",
        [ "film" ] = "motion_picture",
        [ "artwork" ] = "graphic",
        [ "letter" ] = "personal_communication",
        [ "case" ] = "legal_case",
        [ "statute" ] = "legislation"
    };

    /// <summary>Entries of a library that are not works to cite.</summary>
    private static readonly string[] NonBibliographicTypes = [ "attachment", "note", "annotation" ];

    /// <summary>Whether a project record was read from Zotero, desktop or web, rather than imported from a file.</summary>
    public static bool IsZoteroKey( BibliographicKey key ) => key.Provider == Provider;

    private static readonly string[] ContainerFields =
        [ "publicationTitle", "bookTitle", "proceedingsTitle", "encyclopediaTitle", "dictionaryTitle", "websiteTitle", "blogTitle", "forumTitle", "programTitle" ];

    /// <summary>What Zotero calls the publisher of a thesis, a report, a recording and a film.</summary>
    private static readonly string[] PublisherFields = [ "publisher", "university", "institution", "label", "distributor", "studio", "company", "network" ];

    private static readonly string[] SeriesFields = [ "series", "seriesTitle" ];

    /// <summary>The library identity the API reports for an object: the account or group ID, shared by the desktop and web API.</summary>
    internal static string LibraryId( bool group, long id ) => ( group ? GroupLibrary : UserLibrary ) + ":" + id.ToString( CultureInfo.InvariantCulture );

    /// <summary>The path of a library under the API root; the desktop API serves the reader's own library as user 0.</summary>
    internal static string LibraryPath( string library, bool local )
    {
        var separator = library.IndexOf( ':' );
        if ( separator <= 0 || !long.TryParse( library.AsSpan( separator + 1 ), NumberStyles.None, CultureInfo.InvariantCulture, out var id ) )
        {
            throw new ArgumentException( ZoteroErrors.ReferenceProviderUnknownLibrary, nameof( library ) );
        }

        return library[ .. separator ] switch
        {
            UserLibrary => "users/" + ( local ? 0 : id ).ToString( CultureInfo.InvariantCulture ),
            GroupLibrary => "groups/" + id.ToString( CultureInfo.InvariantCulture ),
            _ => throw new ArgumentException( ZoteroErrors.ReferenceProviderUnknownLibrary, nameof( library ) )
        };
    }

    /// <summary>
    /// The path of one page of records under the API root: the library or collection, the reader's search over title,
    /// creators and year, and only bibliographic records. A page larger than <see cref="ReferenceQuery.MaximumPage"/> is refused.
    /// </summary>
    internal static string ItemsPath( ReferenceQuery query, bool local )
    {
        ArgumentNullException.ThrowIfNull( query );
        if ( query.Start < 0 || query.Limit is < 1 or > ReferenceQuery.MaximumPage )
        {
            throw new ArgumentOutOfRangeException( nameof( query ) );
        }

        var scope = LibraryPath( query.Library, local ) + ( query.Collection is null ? "" : "/collections/" + Uri.EscapeDataString( query.Collection ) );
        var search = string.IsNullOrWhiteSpace( query.Search ) ? "" : "&qmode=titleCreatorYear&q=" + Uri.EscapeDataString( query.Search.Trim() );
        var page = string.Create( CultureInfo.InvariantCulture, $"{scope}/items?format=json&include=data&sort=title&direction=asc&start={query.Start}&limit={query.Limit}" );
        return page + BibliographicOnly() + search;
    }

    /// <summary>The query that leaves out attachments, notes and annotations.</summary>
    internal static string BibliographicOnly() => string.Concat( NonBibliographicTypes.Select( type => "&itemType=-" + type ) );

    internal static ReferencePage ReadItems( ReadOnlyMemory<byte> json, int total, int start, CancellationToken ct )
    {
        var items = ImmutableArray.CreateBuilder<BibliographicItem>();
        var skipped = 0;
        foreach ( var element in Array( json ) )
        {
            ct.ThrowIfCancellationRequested();
            if ( ReadItem( element ) is { Metadata.IsValid: true } item )
            {
                items.Add( item );
            }
            else
            {
                skipped ++;
            }
        }

        return new( items.ToImmutable(), Math.Max( total, start + items.Count + skipped ), start, skipped );
    }

    internal static ImmutableArray<ReferenceCollection> ReadCollections( ReadOnlyMemory<byte> json, string library, CancellationToken ct )
    {
        var collections = ImmutableArray.CreateBuilder<ReferenceCollection>();
        foreach ( var element in Array( json ) )
        {
            ct.ThrowIfCancellationRequested();
            var data = Property( element, "data" );
            if ( Text( data, "key" ) is not { Length: > 0 } key || Text( data, "name" ) is not { Length: > 0 } name )
                continue;
            var count = Property( Property( element, "meta" ), "numItems" ) is { ValueKind: JsonValueKind.Number } items && items.TryGetInt32( out var number ) ? number : 0;
            collections.Add( new( library, key, name, Text( data, "parentCollection" ), count ) );
        }

        return collections.ToImmutable();
    }

    /// <summary>The group libraries of a groups listing.</summary>
    internal static ImmutableArray<ReferenceLibraryInfo> ReadGroups( ReadOnlyMemory<byte> json, CancellationToken ct )
    {
        var groups = ImmutableArray.CreateBuilder<ReferenceLibraryInfo>();
        foreach ( var element in Array( json ) )
        {
            ct.ThrowIfCancellationRequested();
            if ( Property( element, "id" ) is { ValueKind: JsonValueKind.Number } id && id.TryGetInt64( out var group ) && group > 0 )
            {
                groups.Add( new( LibraryId( true, group ), Text( Property( element, "data" ), "name" ) ?? LibraryId( true, group ), true ) );
            }
        }

        return groups.ToImmutable();
    }

    private static BibliographicItem? ReadItem( JsonElement element )
    {
        var data = Property( element, "data" );
        var library = Property( element, "library" );
        if ( Text( element, "key" ) is not { Length: > 0 } key || Text( data, "itemType" ) is not { Length: > 0 } type || NonBibliographicTypes.Contains( type ) ||
            Text( library, "type" ) is not { } kind || kind is not ( UserLibrary or GroupLibrary ) ||
            Property( library, "id" ) is not { ValueKind: JsonValueKind.Number } libraryId || !libraryId.TryGetInt64( out var owner ) )
            return null;

        return new( new( Provider, LibraryId( kind == GroupLibrary, owner ), key ),
            new()
            {
                Type = CslTypes.GetValueOrDefault( type, type ),
                Title = Text( data, "title" ),
                Date = Text( data, "date" ),
                Edition = Text( data, "edition" ),
                Doi = Text( data, "DOI" ),
                Isbn = Text( data, "ISBN" ),
                Issn = Text( data, "ISSN" ),
                Language = Text( data, "language" ),
                Container = First( data, ContainerFields ),
                Publisher = First( data, PublisherFields ),
                PublisherPlace = Text( data, "place" ),
                Volume = Text( data, "volume" ),
                Issue = Text( data, "issue" ),
                Pages = Text( data, "pages" ),
                Series = First( data, SeriesFields ),
                SeriesNumber = Text( data, "seriesNumber" ),
                Url = Text( data, "url" ),
                // Zotero gives the moment in UTC; a citation states the day.
                AccessDate = Text( data, "accessDate" )?.Split( 'T', ' ' )[ 0 ],
                Creators = [ .. Creators( data ) ]
            },
            Property( element, "version" ) is { ValueKind: JsonValueKind.Number } version ? version.GetRawText() : null );
    }

    private static IEnumerable<BibliographicCreator> Creators( JsonElement data )
    {
        if ( Property( data, "creators" ) is not { ValueKind: JsonValueKind.Array } creators )
        {
            yield break;
        }
        var candidates = creators.EnumerateArray()
            .Select( creator => new BibliographicCreator( Text( creator, "creatorType" ) ?? "", Text( creator, "lastName" ), Text( creator, "firstName" ), Text( creator, "name" ) ) )
            .Where( candidate => candidate.IsValid );
        foreach ( var candidate in candidates )
        {
            yield return candidate;
        }
    }

    private static JsonElement.ArrayEnumerator Array( ReadOnlyMemory<byte> json )
    {
        try
        {
            using var document = JsonDocument.Parse( json );
            var root = document.RootElement.Clone();
            return root.ValueKind == JsonValueKind.Array ? root.EnumerateArray() : throw new JsonException();
        }
        catch ( JsonException error )
        {
            throw new ReferenceProviderException( ReferenceProviderStatus.InvalidResponse, ZoteroErrors.ReferenceProviderInvalidResponse, error );
        }
    }

    /// <summary>The first of the members that has a text; an item type has one of them.</summary>
    private static string? First( JsonElement item, string[] names ) => names.Select( name => Text( item, name ) ).FirstOrDefault( text => text is not null );

    /// <summary>The text of a member, or null when it is missing or empty.</summary>
    private static string? Text( JsonElement item, string name ) => JsonFields.Text( item, name ) is { Length: > 0 } text ? text : null;
}
