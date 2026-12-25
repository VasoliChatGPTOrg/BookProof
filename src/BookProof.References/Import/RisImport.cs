namespace Vipl.BookProof.References;

internal static class RisImport
{
    internal static ReferenceImport Parse( string source, string library, CancellationToken ct )
    {
        using var reader = new StringReader( source );
        var items = ImmutableArray.CreateBuilder<BibliographicItem>();
        List<( string Tag, string Text )>? fields = null;
        var invalid = 0;
        var malformed = false;
        var outsideRecord = false;
        while ( reader.ReadLine() is { } line )
        {
            ct.ThrowIfCancellationRequested();
            if ( string.IsNullOrWhiteSpace( line ) )
                continue;
            if ( line.Length < 5 || line.AsSpan( 2, 3 ) is not "  -" )
            {
                if ( fields is null )
                {
                    outsideRecord = true;
                }
                else if ( !char.IsWhiteSpace( line[ 0 ] ) )
                {
                    malformed = true;
                }
                else
                {
                    var last = fields[ ^ 1 ];
                    fields[ ^ 1 ] = ( last.Tag, last.Text + "\n" + line.Trim() );
                }
                continue;
            }
            var tag = line[ .. 2 ];
            var value = line[ 5 .. ].Trim();
            switch ( tag )
            {
                case "TY":
                    invalid += fields is null && !outsideRecord ? 0 : 1;
                    fields = [ ( tag, value ) ];
                    malformed = false;
                    outsideRecord = false;
                    break;
                case "ER":
                    if ( fields is not null && !malformed && fields[ 0 ].Text.Length > 0 && ReadItem( fields, library ) is { Metadata.IsValid: true } item )
                    {
                        items.Add( item );
                    }
                    else
                    {
                        invalid ++;
                    }
                    fields = null;
                    outsideRecord = false;
                    break;
                default:
                    if ( fields is null )
                    {
                        outsideRecord = true;
                    }
                    else
                    {
                        fields.Add( ( tag, value ) );
                    }
                    break;
            }
        }
        return new( items.ToImmutable(), invalid + ( fields is null && !outsideRecord ? 0 : 1 ) );
    }

    private static BibliographicItem ReadItem( List<( string Tag, string Text )> fields, string library )
    {
        var values = fields.ToLookup( field => field.Tag, field => field.Text, StringComparer.Ordinal );
        var identity = First( "ID" ) is { } id ? "id:" + id : First( "DO" ) is { } doi ? "doi:" + doi.ToLowerInvariant() :
            "record:" + ReferenceImport.Fingerprint( string.Join( '\n', fields.Select( field => field.Tag + "  - " + field.Text ) ) );
        var serialNumbers = values[ "SN" ].Where( number => number.Length > 0 ).ToLookup( IsIssn );
        return new( new( "ris", library, identity ),
            new()
            {
                Type = First( "TY" ),
                Title = First( "TI", "T1", "CT" ),
                Date = First( "PY", "Y1", "DA" ),
                Edition = First( "ET" ),
                Doi = First( "DO" ),
                Isbn = serialNumbers[ false ].FirstOrDefault(),
                Issn = serialNumbers[ true ].FirstOrDefault(),
                Language = First( "LA" ),
                Container = First( "T2", "JF", "JO", "BT" ),
                Publisher = First( "PB" ),
                PublisherPlace = First( "CY", "PP" ),
                Volume = First( "VL" ),
                Issue = First( "IS" ),
                Pages = First( "SP" ) is { } first && First( "EP" ) is { } last && !first.Contains( '-', StringComparison.Ordinal ) ? first + "-" + last : First( "SP" ),
                Series = First( "T3" ),
                SeriesNumber = First( "T3" ) is null ? null : First( "M1" ),
                Url = First( "UR" ),
                AccessDate = First( "Y2" ),
                Creators = [ .. fields.Where( field => field.Text.Length > 0 && field.Tag is "AU" or "A1" or "ED" or "A2" )
                .Select( field => ReferenceImport.Creator( field.Tag is "ED" or "A2" ? "editor" : "author", field.Text ) ) ]
            } );
        string? First( params string[] tags ) => tags.SelectMany( tag => values[ tag ] ).FirstOrDefault( value => value.Length > 0 );
    }

    private static bool IsIssn( string value )
    {
        var digits = value.Replace( "-", "" ).Replace( " ", "" );
        return digits.Length == 8 && digits.AsSpan( 0, 7 ).IndexOfAnyExceptInRange( '0', '9' ) < 0 &&
            ( char.IsAsciiDigit( digits[ 7 ] ) || digits[ 7 ] is 'X' or 'x' );
    }
}
