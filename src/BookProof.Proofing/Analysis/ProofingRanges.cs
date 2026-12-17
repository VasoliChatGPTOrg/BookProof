using System.Security.Cryptography;
using System.Text;

namespace Vipl.BookProof.Proofing;

public static class ProofingRanges
{
    private const int ContextCharacters = 16;

    public static bool MatchesSource( this ProofingExclusion entry, string source ) => entry.Start >= 0 && entry.Length > 0 && entry.Start <= source.Length - entry.Length &&
        entry.Fingerprint == FingerprintOf( source, entry.Start, entry.Length );

    public static bool Intersects( this ProofingExclusion entry, SourceTextRange range ) => entry.Start < range.Offset + range.Length && range.Offset < entry.Start + entry.Length;

    public static List<ProofingExclusion> Change( IReadOnlyList<ProofingExclusion> current, string path, string source,
        int anchor, int active, bool exclude )
    {
        SourceStructure.CheckRange( source, anchor, active );
        var before = Math.Min( anchor, active );
        var after = Math.Max( anchor, active );
        if ( before == after )
            return [ .. current ];
        var result = current.Where( entry => entry.Path != path ).ToList();
        var ranges = current.Where( entry => entry.Path == path && entry.MatchesSource( source ) ).OrderBy( entry => entry.Start );
        foreach ( var range in ranges )
        {
            var end = range.Start + range.Length;
            if ( end < before || range.Start > after )
            {
                result.Add( range );
                continue;
            }
            if ( exclude )
            {
                before = Math.Min( before, range.Start );
                after = Math.Max( after, end );
                continue;
            }
            Add( range.Start, Math.Min( before, end ) );
            Add( Math.Max( after, range.Start ), end );
        }
        if ( exclude )
        {
            Add( before, after );
        }
        return [ .. result.OrderBy( entry => entry.Path, StringComparer.Ordinal ).ThenBy( entry => entry.Start ) ];

        void Add( int start, int end )
        {
            if ( start < end )
            {
                result.Add( new( path, start, end - start, FingerprintOf( source, start, end - start ) ) );
            }
        }
    }

    private static string FingerprintOf( string source, int start, int length )
    {
        var first = Math.Max( 0, start - ContextCharacters );
        var last = start + length + Math.Min( ContextCharacters, source.Length - start - length );
        return Convert.ToHexString( SHA256.HashData( Encoding.UTF8.GetBytes( source[ first .. last ] ) ) );
    }
}
