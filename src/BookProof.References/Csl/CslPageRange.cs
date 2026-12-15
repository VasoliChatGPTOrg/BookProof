using static Vipl.BookProof.References.CslVocabulary;

namespace Vipl.BookProof.References;

/// <summary>
/// The page-range-format rules of the CSL 1.0.2 appendix "Page Range Formats": the second number of a range is first expanded
/// to all its digits, then shortened as the format states. A style without the attribute renders the range as written.
/// </summary>
internal static class CslPageRange
{
    /// <summary>The fewest digits minimal-two and the Chicago rules keep of the second number.</summary>
    private const int MinimalTwoDigits = 2;

    /// <summary>The length of the four-digit numbers whose ranges the Chicago 15th edition rules write in full when three digits change.</summary>
    private const int ChicagoFullRangeLength = 4;

    private const int ChicagoFullRangeChangedDigits = 3;

    /// <summary>The second number of the range from <paramref name="first"/> to <paramref name="last"/>; an unknown format, already reported, renders it as written.</summary>
    internal static string Last( string first, string last, string? format )
    {
        if ( format is not ( PageRangeFormats.Expanded or PageRangeFormats.Minimal or PageRangeFormats.MinimalTwo or PageRangeFormats.Chicago or
            PageRangeFormats.Chicago15 or PageRangeFormats.Chicago16 ) )
            return last;
        var expanded = last.Length < first.Length ? first[ .. ^ last.Length ] + last : last;
        if ( format == PageRangeFormats.Expanded || !Ascending( first, expanded ) )
            return expanded;

        var changed = first.Length == expanded.Length ? expanded.Length - CommonPrefix( first, expanded ) : expanded.Length;
        return format switch
        {
            PageRangeFormats.Minimal => Keep( expanded, changed, 1 ),
            PageRangeFormats.MinimalTwo => Keep( expanded, changed, MinimalTwoDigits ),
            PageRangeFormats.Chicago or PageRangeFormats.Chicago15 => first.Length == ChicagoFullRangeLength && changed >= ChicagoFullRangeChangedDigits
                ? expanded
                : Chicago( first, expanded, changed ),
            _ => Chicago( first, expanded, changed )
        };
    }

    /// <summary>
    /// The Chicago rules: below 100 and at multiples of 100 all digits; from 101 to 109 of each hundred only the changed part;
    /// from 110 to 199 two digits, or more when more change.
    /// </summary>
    private static string Chicago( string first, string expanded, int changed )
    {
        var significant = first.TrimStart( '0' );
        if ( significant.Length <= MinimalTwoDigits || significant.EndsWith( "00", StringComparison.Ordinal ) )
            return expanded;
        return Keep( expanded, changed, significant[ ^ MinimalTwoDigits ] == '0' ? 1 : MinimalTwoDigits );
    }

    private static string Keep( string expanded, int changed, int fewest ) => expanded[ ^ Math.Min( expanded.Length, Math.Max( changed, fewest ) ) .. ];

    private static int CommonPrefix( string first, string last )
    {
        var length = 0;
        while ( length < first.Length && first[ length ] == last[ length ] )
        {
            length ++;
        }
        return length;
    }

    /// <summary>Whether the second number is greater than the first; a descending or equal range is not shortened.</summary>
    private static bool Ascending( string first, string last )
    {
        var a = first.TrimStart( '0' );
        var b = last.TrimStart( '0' );
        return a.Length != b.Length ? a.Length < b.Length : string.CompareOrdinal( a, b ) < 0;
    }
}
