using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;

namespace Vipl.BookProof.Core;

/// <summary>A PDF name such as <c>/Font</c>, without its slash.</summary>
internal sealed record PdfName( string Value );

/// <summary>A reference to an indirect object by its number.</summary>
internal readonly record struct PdfReference( int Number );

/// <summary>A PDF string as its bytes.</summary>
internal sealed record PdfString( byte[] Bytes );

/// <summary>An operator of a content stream, or a keyword the syntax does not give a value.</summary>
internal sealed record PdfKeyword( string Value );

/// <summary>A stream object: its dictionary and its data as the file holds it.</summary>
internal sealed record PdfStream( Dictionary<string, object?> Dictionary, ReadOnlyMemory<byte> Data );

/// <summary>
/// Reads the objects of a PDF file from its bytes (#596), independently of the engine that wrote it, for the preflight to
/// state what the file actually holds. It reads the classic syntax the print writes: indirect objects with their streams,
/// the trailer or a cross-reference stream naming the catalog, and Flate-compressed streams. A dictionary is a
/// <see cref="Dictionary{TKey,TValue}"/> by key without the slash, an array a <see cref="List{T}"/>, a number a
/// <see cref="double"/>. Malformed input ends a value early instead of throwing past the reader.
/// </summary>
internal sealed partial class PdfFileSyntax
{
    /// <summary>The deepest nesting of arrays and dictionaries read; deeper input is malformed or hostile.</summary>
    private const int MaximumNesting = 64;

    /// <summary>The most bytes one stream may decompress to; a larger stream is left unread rather than exhausting memory.</summary>
    private const int MaximumDecodedLength = 64 * 1024 * 1024;

    private readonly byte[] _bytes;
    private readonly Dictionary<int, object?> _objects = [];

    private PdfFileSyntax( byte[] bytes ) => _bytes = bytes;

    /// <summary>The catalog dictionary the trailer names, or null when the file names none.</summary>
    internal Dictionary<string, object?>? Catalog { get; private set; }

    /// <summary>The objects by number; a later definition of the same number replaces the earlier, as an update does.</summary>
    internal IReadOnlyDictionary<int, object?> Objects => _objects;

    /// <exception cref="InvalidDataException">The bytes are not a PDF file.</exception>
    internal static PdfFileSyntax Read( ReadOnlySpan<byte> pdf )
    {
        if ( !pdf.StartsWith( "%PDF-"u8 ) )
        {
            throw new InvalidDataException( ErrorText.ThePrintPdfCannotBeReadBack );
        }
        var file = new PdfFileSyntax( pdf.ToArray() );
        file.IndexObjects();
        file.Catalog = file.FindCatalog();
        return file;
    }

    /// <summary>The value itself, or the object a reference names; null for a reference to nothing.</summary>
    internal object? Resolve( object? value )
    {
        for ( var hops = 0; value is PdfReference reference && hops < MaximumNesting; hops ++ )
        {
            value = _objects.GetValueOrDefault( reference.Number );
        }

        return value is PdfReference ? null : value;
    }

    internal Dictionary<string, object?>? Dictionary( object? value ) => Resolve( value ) switch
    {
        Dictionary<string, object?> dictionary => dictionary,
        PdfStream stream => stream.Dictionary,
        _ => null
    };

    internal List<object?> Array( object? value ) => Resolve( value ) switch
    {
        List<object?> array => array,
        null => [],
        var single => [ single ]
    };

    internal double? Number( object? value ) => Resolve( value ) as double?;

    internal string? Name( object? value ) => ( Resolve( value ) as PdfName )?.Value;

    internal static object? Entry( Dictionary<string, object?>? dictionary, string key ) => dictionary?.GetValueOrDefault( key );

    /// <summary>The decoded data of a stream: Flate-compressed or plain; null for another filter or data that cannot be decoded.</summary>
    internal byte[]? Decoded( object? value )
    {
        if ( Resolve( value ) is not PdfStream stream )
            return null;

        var filters = Array( Entry( stream.Dictionary, "Filter" ) ).Select( Name ).ToList();
        if ( filters.Count == 0 )
            return stream.Data.ToArray();
        if ( filters is not [ "FlateDecode" ] )
            return null;

        try
        {
            using var compressed = new MemoryStream( stream.Data.ToArray(), writable: false );
            using var inflater = new ZLibStream( compressed, CompressionMode.Decompress );
            using var decoded = new MemoryStream();
            var buffer = new byte[ 81920 ];
            int read;
            while ( ( read = inflater.Read( buffer ) ) > 0 )
            {
                decoded.Write( buffer, 0, read );
                if ( decoded.Length > MaximumDecodedLength )
                    return null;
            }

            return decoded.ToArray();
        }
        catch ( InvalidDataException )
        {
            return null;
        }
    }

    /// <summary>The values and operators of a content stream in order.</summary>
    internal static IEnumerable<object?> Tokens( byte[] content )
    {
        var reader = new Reader( content, 0 );
        while ( reader.SkipSpace() )
        {
            var start = reader.Position;
            var value = reader.Value( 0 );
            if ( value is PdfKeyword { Value: "BI" } )
            {
                reader.SkipInlineImage();
            }

            yield return value;
            if ( reader.Position == start )
            {
                reader.Position ++;
            }
        }
    }

    /// <summary>Text of a string as PDF text: UTF-16 with its byte order mark, otherwise one byte per character.</summary>
    internal static string Text( object? value ) => value switch
    {
        PdfString { Bytes: [ 0xFE, 0xFF, .. var utf16 ] } => Encoding.BigEndianUnicode.GetString( utf16 ),
        PdfString text => Encoding.Latin1.GetString( text.Bytes ),
        _ => ""
    };

    private void IndexObjects()
    {
        var text = Encoding.Latin1.GetString( _bytes );
        var next = 0;
        foreach ( Match header in ObjectHeader().Matches( text ) )
        {
            if ( header.Index < next )
                continue;

            var reader = new Reader( _bytes, header.Index + header.Length );
            reader.SkipSpace();
            var value = reader.Value( 0 );
            reader.SkipSpace();
            if ( value is Dictionary<string, object?> dictionary && reader.Keyword( "stream" ) )
            {
                value = reader.Stream( dictionary );
            }

            _objects[ int.Parse( header.Groups[ "number" ].ValueSpan, CultureInfo.InvariantCulture ) ] = value;
            next = reader.Position;
        }
    }

    private Dictionary<string, object?>? FindCatalog()
    {
        var text = Encoding.Latin1.GetString( _bytes );
        var trailer = text.LastIndexOf( "trailer", StringComparison.Ordinal );
        if ( trailer >= 0 )
        {
            var reader = new Reader( _bytes, trailer + "trailer".Length );
            reader.SkipSpace();
            if ( Dictionary( Entry( reader.Value( 0 ) as Dictionary<string, object?>, "Root" ) ) is { } root )
                return root;
        }

        var dictionaries = _objects.Values.Select( Dictionary ).OfType<Dictionary<string, object?>>().ToList();
        return dictionaries.Where( dictionary => Name( Entry( dictionary, "Type" ) ) == "XRef" ).Select( dictionary => Dictionary( Entry( dictionary, "Root" ) ) ).LastOrDefault( root => root is not null )
               ?? dictionaries.LastOrDefault( dictionary => Name( Entry( dictionary, "Type" ) ) == "Catalog" );
    }

    /// <summary>A character of a name written as <c>#</c> and two hexadecimal digits.</summary>
    [ GeneratedRegex( "#[0-9A-Fa-f]{2}" ) ]
    private static partial Regex NameEscape();

    [ GeneratedRegex( @"(?<![0-9])(?<number>[0-9]+)[ \t\r\n\f\0]+[0-9]+[ \t\r\n\f\0]+obj(?![A-Za-z])" ) ]
    private static partial Regex ObjectHeader();

    /// <summary>Reads values from a position of the bytes; it never reads past their end.</summary>
    private sealed class Reader( byte[] bytes, int position )
    {
        internal int Position { get; set; } = position;

        private bool AtEnd => Position >= bytes.Length;

        private byte Current => bytes[ Position ];

        /// <summary>Skips white space and comments; false at the end of the bytes.</summary>
        internal bool SkipSpace()
        {
            while ( !AtEnd )
            {
                if ( Current == '%' )
                {
                    while ( !AtEnd && Current is not ( ( byte ) '\r' or ( byte ) '\n' ) )
                    {
                        Position ++;
                    }
                }
                else if ( IsSpace( Current ) )
                {
                    Position ++;
                }
                else
                {
                    return true;
                }
            }

            return false;
        }

        internal bool Keyword( string keyword )
        {
            if ( !bytes.AsSpan( Position ).StartsWith( Encoding.ASCII.GetBytes( keyword ) ) )
                return false;

            Position += keyword.Length;
            return true;
        }

        internal object? Value( int depth )
        {
            if ( !SkipSpace() || depth > MaximumNesting )
                return null;

            switch ( Current )
            {
                case ( byte ) '/':
                    Position ++;
                    return new PdfName( NameEscape().Replace( Regular(), escape => ( ( char ) Convert.ToByte( escape.ValueSpan[ 1 .. ].ToString(), 16 ) ).ToString() ) );
                case ( byte ) '[':
                    Position ++;
                    return Array( depth );
                case ( byte ) '<' when Position + 1 < bytes.Length && bytes[ Position + 1 ] == '<':
                    Position += 2;
                    return Dictionary( depth );
                case ( byte ) '<':
                    Position ++;
                    return HexString();
                case ( byte ) '(':
                    Position ++;
                    return LiteralString();
                case ( byte ) ']' or ( byte ) '>' or ( byte ) ')' or ( byte ) '{' or ( byte ) '}':
                    Position ++;
                    return new PdfKeyword( ( ( char ) bytes[ Position - 1 ] ).ToString() );
            }

            var token = Regular();
            if ( token.Length == 0 )
            {
                Position ++;
                return null;
            }

            if ( !double.TryParse( token, NumberStyles.Float, CultureInfo.InvariantCulture, out var number ) )
            {
                return token switch
                {
                    "true" => true,
                    "false" => false,
                    "null" => null,
                    _ => new PdfKeyword( token )
                };
            }

            // An integer followed by a generation and R is a reference.
            var after = Position;
            if ( token.All( char.IsAsciiDigit ) && SkipSpace() && Regular() is { Length: > 0 } generation && generation.All( char.IsAsciiDigit ) && SkipSpace() && Keyword( "R" ) )
                return new PdfReference( int.Parse( token, CultureInfo.InvariantCulture ) );

            Position = after;
            return number;
        }

        internal PdfStream Stream( Dictionary<string, object?> dictionary )
        {
            if ( !AtEnd && Current == '\r' )
            {
                Position ++;
            }

            if ( !AtEnd && Current == '\n' )
            {
                Position ++;
            }

            var start = Math.Min( Position, bytes.Length );
            var length = dictionary.GetValueOrDefault( "Length" ) is double stated && stated >= 0 && start + stated <= bytes.Length ? ( int ) stated : - 1;
            if ( length < 0 || !EndsStreamAt( start + length ) )
            {
                var end = bytes.AsSpan( start ).IndexOf( "endstream"u8 );
                length = end < 0 ? bytes.Length - start : end;
                while ( length > 0 && bytes[ start + length - 1 ] is ( byte ) '\r' or ( byte ) '\n' )
                {
                    length --;
                }
            }

            Position = start + length;
            SkipSpace();
            Keyword( "endstream" );
            return new( dictionary, bytes.AsMemory( start, length ) );
        }

        /// <summary>Moves past the data of an inline image, which ends with <c>EI</c> between white space.</summary>
        internal void SkipInlineImage()
        {
            var data = bytes.AsSpan( Position ).IndexOf( "ID"u8 );
            if ( data < 0 )
            {
                Position = bytes.Length;
                return;
            }

            for ( Position += data + 2; Position + 2 < bytes.Length; Position ++ )
            {
                if ( IsSpace( bytes[ Position ] ) && bytes[ Position + 1 ] == 'E' && bytes[ Position + 2 ] == 'I' && ( Position + 3 == bytes.Length || IsSpace( bytes[ Position + 3 ] ) ) )
                {
                    Position += 3;
                    return;
                }
            }

            Position = bytes.Length;
        }

        private bool EndsStreamAt( int end )
        {
            var probe = new Reader( bytes, end );
            probe.SkipSpace();
            return probe.Keyword( "endstream" );
        }

        private List<object?> Array( int depth )
        {
            List<object?> items = [];
            while ( SkipSpace() && Current != ']' )
            {
                var start = Position;
                items.Add( Value( depth + 1 ) );
                if ( Position == start )
                    break;
            }

            Position ++;
            return items;
        }

        private Dictionary<string, object?> Dictionary( int depth )
        {
            Dictionary<string, object?> entries = new( StringComparer.Ordinal );
            while ( SkipSpace() && Current != '>' )
            {
                var start = Position;
                if ( Value( depth + 1 ) is PdfName key )
                {
                    entries[ key.Value ] = Value( depth + 1 );
                }

                if ( Position == start )
                    break;
            }

            Position += 2;
            return entries;
        }

        private PdfString HexString()
        {
            List<byte> data = [];
            var high = - 1;
            for ( ; !AtEnd && Current != '>'; Position ++ )
            {
                var digit = HexDigit( Current );
                if ( digit < 0 )
                    continue;

                if ( high < 0 )
                {
                    high = digit;
                }
                else
                {
                    data.Add( ( byte ) ( high * 16 + digit ) );
                    high = - 1;
                }
            }

            if ( high >= 0 )
            {
                data.Add( ( byte ) ( high * 16 ) );
            }

            Position ++;
            return new( [ .. data ] );
        }

        private PdfString LiteralString()
        {
            List<byte> data = [];
            for ( var nesting = 0; !AtEnd; Position ++ )
            {
                var current = Current;
                if ( current == '\\' && Position + 1 < bytes.Length )
                {
                    Position ++;
                    data.Add( Escaped( Current ) );
                    continue;
                }

                if ( current == ')' && nesting -- == 0 )
                {
                    Position ++;
                    break;
                }

                if ( current == '(' )
                {
                    nesting ++;
                }

                data.Add( current );
            }

            return new( [ .. data ] );
        }

        private static byte Escaped( byte escaped ) => escaped switch
        {
            ( byte ) 'n' => ( byte ) '\n',
            ( byte ) 'r' => ( byte ) '\r',
            ( byte ) 't' => ( byte ) '\t',
            ( byte ) 'b' => ( byte ) '\b',
            ( byte ) 'f' => ( byte ) '\f',
            _ => escaped
        };

        private string Regular()
        {
            var start = Position;
            while ( !AtEnd && !IsSpace( Current ) && !IsDelimiter( Current ) )
            {
                Position ++;
            }

            return Encoding.Latin1.GetString( bytes, start, Position - start );
        }

        private static bool IsSpace( byte value ) => value is ( byte ) ' ' or ( byte ) '\t' or ( byte ) '\r' or ( byte ) '\n' or ( byte ) '\f' or 0;

        private static bool IsDelimiter( byte value ) => value is ( byte ) '(' or ( byte ) ')' or ( byte ) '<' or ( byte ) '>' or ( byte ) '[' or ( byte ) ']' or ( byte ) '{' or ( byte ) '}' or ( byte ) '/' or ( byte ) '%';

        private static int HexDigit( byte value ) => value switch
        {
            >= ( byte ) '0' and <= ( byte ) '9' => value - '0',
            >= ( byte ) 'a' and <= ( byte ) 'f' => value - 'a' + 10,
            >= ( byte ) 'A' and <= ( byte ) 'F' => value - 'A' + 10,
            _ => - 1
        };
    }
}
