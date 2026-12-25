using System.Globalization;
using System.Text;
using Vipl.BookProof.References.Localization;

namespace Vipl.BookProof.References;

internal static class BibTeXImport
{
    internal static ReferenceImport Parse( string source, string library, CancellationToken ct ) => new Reader( source, library, ct ).Read();

    private sealed class Reader( string source, string library, CancellationToken ct )
    {
        private static readonly string[] Months = [ "jan", "feb", "mar", "apr", "may", "jun", "jul", "aug", "sep", "oct", "nov", "dec" ];
        private readonly Dictionary<string, string> _variables = new( StringComparer.OrdinalIgnoreCase );
        private int _position;
        private long _expandedCharacters;

        internal ReferenceImport Read()
        {
            var items = ImmutableArray.CreateBuilder<BibliographicItem>();
            var invalid = 0;
            var found = false;
            while ( MoveToEntry() )
            {
                found = true;
                ct.ThrowIfCancellationRequested();
                var start = _position ++;
                try
                {
                    if ( Entry() is { } item )
                    {
                        if ( item.Metadata.IsValid )
                        {
                            items.Add( item );
                        }
                        else
                        {
                            invalid ++;
                        }
                    }
                }
                catch ( InvalidDataException )
                {
                    invalid ++;
                    // A malformed entry cannot hide a later directive that starts its own line.
                    _position = NextLineEntry( start );
                }
            }
            return new( items.ToImmutable(),
                !found && !string.IsNullOrWhiteSpace( source ) && source.Split( '\n' )
                .Any( line => line.TrimStart() is { Length: > 0 } text && !text.StartsWith( '%' ) ) ? 1 : invalid );
        }

        private BibliographicItem? Entry()
        {
            var type = Identifier().ToLowerInvariant();
            SkipTrivia();
            var opening = Peek;
            Require( opening is '{' or '(' );
            _position ++;
            var closing = opening == '{' ? '}' : ')';
            switch ( type )
            {
                case "comment":
                    _ = Delimited( opening, closing );
                    return null;
                case "preamble":
                    _ = Value();
                    Require( Take( closing ) );
                    return null;
                case "string":
                    var variable = Identifier();
                    Require( Take( '=' ) );
                    var value = Value();
                    _ = Take( ',' );
                    Require( Take( closing ) );
                    _variables[ variable ] = value;
                    return null;
            }

            var key = Identifier();
            var fields = new Dictionary<string, string>( StringComparer.OrdinalIgnoreCase );
            while ( !Take( closing ) )
            {
                Require( Take( ',' ) );
                if ( Take( closing ) )
                    break;
                ct.ThrowIfCancellationRequested();
                var field = Identifier();
                Require( Take( '=' ) );
                Require( fields.TryAdd( field, Value() ) );
            }
            return Item( key, type, fields );
        }

        private BibliographicItem Item( string key, string type, Dictionary<string, string> fields )
        {
            return new( new( "bibtex", library, key ),
                new()
                {
                    Type = type,
                    Title = Field( "title" ),
                    Date = Field( "date" ) ?? Date( Field( "year" ), Field( "month" ), Field( "day" ) ),
                    Edition = Field( "edition" ),
                    Doi = Field( "doi" ),
                    Isbn = Field( "isbn" ),
                    Issn = Field( "issn" ),
                    Language = Field( "language" ) ?? Field( "langid" ),
                    Container = Field( "journal" ) ?? Field( "journaltitle" ) ?? Field( "booktitle" ),
                    Publisher = Field( "publisher" ) ?? Field( "school" ) ?? Field( "institution" ) ?? Field( "organization" ),
                    PublisherPlace = Field( "address" ) ?? Field( "location" ),
                    Volume = Field( "volume" ),
                    Issue = Field( "issue" ) ?? ( Field( "series" ) is null ? Field( "number" ) : null ),
                    Pages = Field( "pages" )?.Replace( "--", "-", StringComparison.Ordinal ),
                    Series = Field( "series" ),
                    SeriesNumber = Field( "series" ) is null ? null : Field( "number" ),
                    Url = Field( "url" ),
                    AccessDate = Field( "urldate" ),
                    Creators = [ .. Names( fields, "author" ), .. Names( fields, "editor" ), .. Names( fields, "translator" ) ]
                } );
            string? Field( string field ) => fields.GetValueOrDefault( field ) is { } value ? Plain( value ) : null;
        }

        private static IEnumerable<BibliographicCreator> Names( Dictionary<string, string> fields, string role )
        {
            if ( !fields.TryGetValue( role, out var text ) )
            {
                yield break;
            }
            var start = 0;
            var braces = 0;
            const string separator = " and ";
            for ( var index = 0; index < text.Length; index ++ )
            {
                if ( text[ index ] == '\\' )
                {
                    index ++;
                    continue;
                }
                braces += text[ index ] switch
                {
                    '{' => 1,
                    '}' => - 1,
                    _ => 0
                };
                if ( braces != 0 || !text.AsSpan( index ).StartsWith( separator, StringComparison.OrdinalIgnoreCase ) )
                    continue;
                if ( Name( role, text[ start .. index ] ) is { } creator )
                {
                    yield return creator;
                }
                index += separator.Length - 1;
                start = index + 1;
            }
            if ( Name( role, text[ start .. ] ) is { } last )
            {
                yield return last;
            }
        }

        private static BibliographicCreator? Name( string role, string raw )
        {
            var text = raw.Trim();
            var name = Plain( text );
            if ( name.Length == 0 )
                return null;
            return text.StartsWith( '{' ) && text.EndsWith( '}' ) ? new( role, Literal: name ) : ReferenceImport.Creator( role, name );
        }

        private static string? Date( string? year, string? month, string? day )
        {
            if ( year is null || month is null )
                return year;
            var standard = Array.IndexOf( Months, month.ToLowerInvariant() ) + 1;
            if ( standard > 0 )
            {
                month = standard.ToString( "00", CultureInfo.InvariantCulture );
            }
            return day is null ? year + "-" + month.PadLeft( 2, '0' ) : year + "-" + month.PadLeft( 2, '0' ) + "-" + day.PadLeft( 2, '0' );
        }

        private static string Plain( string value )
        {
            var text = new StringBuilder( value.Length );
            for ( var index = 0; index < value.Length; index ++ )
            {
                var character = value[ index ];
                if ( character is '{' or '}' )
                    continue;
                text.Append( character );
                if ( character == '\\' && index + 1 < value.Length )
                {
                    text.Append( value[ ++ index ] );
                }
            }
            return text.ToString().Trim();
        }

        private string Value()
        {
            var value = new StringBuilder();
            do
            {
                var segment = Atom();
                _expandedCharacters += segment.Length;
                Require( _expandedCharacters <= Book.MaximumResourceBytes );
                value.Append( segment );
            } while ( Take( '#' ) );
            return value.ToString();
        }

        private string Atom()
        {
            if ( Take( '{' ) )
                return Delimited( '{', '}' );
            if ( Take( '"' ) )
                return Delimited( '{', '"' );
            var token = Identifier();
            if ( _variables.TryGetValue( token, out var value ) )
                return value;
            if ( token.All( char.IsAsciiDigit ) || Months.Contains( token, StringComparer.OrdinalIgnoreCase ) )
                return token;
            throw new InvalidDataException( ReferencesErrors.ReferenceImportMalformed );
        }

        private string Delimited( char opening, char closing )
        {
            var start = _position;
            var depth = 0;
            while ( _position < source.Length )
            {
                ct.ThrowIfCancellationRequested();
                var current = source[ _position ++ ];
                if ( current == '\\' && _position < source.Length )
                {
                    _position ++;
                }
                else if ( current == closing && depth == 0 )
                    return source[ start .. ( _position - 1 ) ];
                else if ( current == opening )
                {
                    depth ++;
                }
                else if ( depth > 0 && current == ( closing == '"' ? '}' : closing ) )
                {
                    depth --;
                }
            }
            throw new InvalidDataException( ReferencesErrors.ReferenceImportMalformed );
        }

        private int NextLineEntry( int start )
        {
            var newline = source.IndexOf( '\n', start );
            while ( newline >= 0 )
            {
                var index = newline + 1;
                while ( index < source.Length && source[ index ] is ' ' or '\t' )
                {
                    index ++;
                }
                if ( index < source.Length && source[ index ] == '@' )
                    return index;
                newline = source.IndexOf( '\n', index );
            }
            return source.Length;
        }

        private string Identifier()
        {
            SkipTrivia();
            var start = _position;
            while ( Peek != '\0' && !char.IsWhiteSpace( Peek ) && Peek is not ( ',' or '=' or '(' or ')' or '{' or '}' or '"' or '#' or '%' or '@' ) )
            {
                _position ++;
            }
            Require( _position > start );
            return source[ start .. _position ];
        }

        private bool MoveToEntry()
        {
            SkipTrivia();
            while ( _position < source.Length && Peek != '@' )
            {
                _position ++;
                SkipTrivia();
            }
            return _position < source.Length;
        }

        private bool Take( char token )
        {
            SkipTrivia();
            if ( Peek != token )
                return false;
            _position ++;
            return true;
        }

        private void SkipTrivia()
        {
            while ( _position < source.Length )
            {
                if ( char.IsWhiteSpace( Peek ) )
                {
                    _position ++;
                }
                else if ( Peek == '%' )
                {
                    var next = source.IndexOf( '\n', _position );
                    _position = next < 0 ? source.Length : next + 1;
                }
                else
                    return;
            }
        }

        private char Peek => _position < source.Length ? source[ _position ] : '\0';

        private static void Require( bool valid )
        {
            if ( !valid )
            {
                throw new InvalidDataException( ReferencesErrors.ReferenceImportMalformed );
            }
        }
    }
}
