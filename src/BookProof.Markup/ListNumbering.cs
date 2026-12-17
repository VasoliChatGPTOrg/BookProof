using Vipl.BookProof.Markup.Localization;
using System.Globalization;

namespace Vipl.BookProof.Markup;

/// <summary>Author counters shared by native list markers and structural source edits.</summary>
public static class ListNumbering
{
    public static ImmutableArray<long> Ordinals( string? start, bool reversed, IEnumerable<string?> itemValues )
    {
        var values = itemValues.ToArray();
        var ordinal = Number( start ) ?? ( reversed ? values.Length : 1 );
        var result = ImmutableArray.CreateBuilder<long>( values.Length );
        for ( var index = 0; index < values.Length; index ++ )
        {
            ordinal = Number( values[ index ] ) ?? ordinal;
            result.Add( ordinal );
            if ( index + 1 == values.Length )
                continue;
            if ( reversed ? ordinal == long.MinValue : ordinal == long.MaxValue )
            {
                throw new InvalidDataException( MarkupErrors.UnsupportedListCounter );
            }
            ordinal += reversed ? - 1 : 1;
        }
        return result.MoveToImmutable();
    }

    private static long? Number( string? value ) => long.TryParse( value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var number ) ? number : null;
}
