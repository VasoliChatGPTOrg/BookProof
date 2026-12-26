using System.Globalization;
using System.Text.Json;
using Vipl.BookProof.References.Localization;
using static Vipl.BookProof.References.JsonFields;

namespace Vipl.BookProof.References;

internal static class CslJsonImport
{
    internal static ReferenceImport Parse( ReadOnlyMemory<byte> bytes, string library, CancellationToken ct )
    {
        using var document = JsonDocument.Parse( bytes, new JsonDocumentOptions
        {
            AllowDuplicateProperties = false
        } );
        if ( document.RootElement.ValueKind != JsonValueKind.Array )
        {
            throw new InvalidDataException( ReferencesErrors.ReferenceImportMalformed );
        }
        var items = ImmutableArray.CreateBuilder<BibliographicItem>();
        var invalid = 0;
        foreach ( var element in document.RootElement.EnumerateArray() )
        {
            ct.ThrowIfCancellationRequested();
            if ( ReadItem( element, library ) is { Metadata.IsValid: true } item )
            {
                items.Add( item );
            }
            else
            {
                invalid ++;
            }
        }
        return new( items.ToImmutable(), invalid );
    }

    private static BibliographicItem? ReadItem( JsonElement item, string library )
    {
        if ( Text( item, "id", allowNumber: true ) is not { Length: > 0 } id )
            return null;
        return new( new( "csl-json", library, id ),
            new()
            {
                Type = Text( item, "type" ),
                Title = Text( item, "title" ),
                Date = Date( item, "issued" ),
                Edition = Text( item, "edition", allowNumber: true ),
                Doi = Text( item, "DOI" ),
                Isbn = Text( item, "ISBN" ),
                Issn = Text( item, "ISSN" ),
                Language = Text( item, "language" ),
                Container = Text( item, "container-title" ),
                Publisher = Text( item, "publisher" ),
                PublisherPlace = Text( item, "publisher-place" ),
                Volume = Text( item, "volume", allowNumber: true ),
                Issue = Text( item, "issue", allowNumber: true ),
                Pages = Text( item, "page", allowNumber: true ),
                Series = Text( item, "collection-title" ),
                SeriesNumber = Text( item, "collection-number", allowNumber: true ),
                Url = Text( item, "URL" ),
                AccessDate = Date( item, BibliographicMetadata.AccessedVariable ),
                Creators = [ .. Creators( item ) ]
            } );
    }

    private static string? Date( JsonElement item, string variable )
    {
        var stated = Property( item, variable );
        if ( ( Text( stated, "literal" ) ?? Text( stated, "raw" ) ) is { } original )
            return original;
        if ( Property( stated, "date-parts" ) is not { ValueKind: JsonValueKind.Array } parts )
            return null;
        var dates = new List<string>();
        foreach ( var date in parts.EnumerateArray() )
        {
            if ( date.ValueKind != JsonValueKind.Array || date.GetArrayLength() is < 1 or > 3 ||
                date.EnumerateArray().Any( part => part.ValueKind != JsonValueKind.Number || !part.TryGetInt32( out _ ) ) )
                return null;
            dates.Add( string.Join( "-", date.EnumerateArray().Select( ( part, index ) => part.GetInt32().ToString( index == 0 ? "0" : "00", CultureInfo.InvariantCulture ) ) ) );
        }
        return dates.Count > 0 ? string.Join( "/", dates ) : null;
    }

    private static IEnumerable<BibliographicCreator> Creators( JsonElement item )
    {
        foreach ( var role in new[] { "author", "editor", "translator" } )
        {
            if ( Property( item, role ) is not { ValueKind: JsonValueKind.Array } values )
                continue;
            foreach ( var creator in values.EnumerateArray() )
            {
                var family = Text( creator, "family" );
                var particle = Text( creator, "non-dropping-particle" );
                if ( !string.IsNullOrWhiteSpace( family ) && !string.IsNullOrWhiteSpace( particle ) )
                {
                    family = particle + " " + family;
                }
                yield return new( role, family, Text( creator, "given" ), Text( creator, "literal" ) );
            }
        }
    }
}
