using System.Security.Cryptography;
using System.Text;

namespace Vipl.BookProof.Core;

/// <summary>A project-only exclusion tied to an exact XHTML source range and its surrounding text.</summary>
public sealed record ProofingExclusion( string Path, int Start, int Length, string Fingerprint )
{
    private const int ContextCharacters = 16;
    private const int FingerprintLength = 64;

    public bool MatchesSource( string source ) => Start >= 0 && Length > 0 && Start <= source.Length - Length &&
        Fingerprint == FingerprintOf( source, Start, Length );

    public bool Intersects( SourceTextRange range ) => Start < range.Offset + range.Length && range.Offset < Start + Length;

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
        return result.OrderBy( entry => entry.Path, StringComparer.Ordinal ).ThenBy( entry => entry.Start ).ToList();

        void Add( int start, int end )
        {
            if ( start < end )
            {
                result.Add( new( path, start, end - start, FingerprintOf( source, start, end - start ) ) );
            }
        }
    }

    internal static List<ProofingExclusion> Restore( IEnumerable<ProofingExclusion>? saved ) =>
        saved?.Where( entry => entry is not null && !string.IsNullOrWhiteSpace( entry.Path ) && entry.Start >= 0 && entry.Length > 0 &&
            entry.Fingerprint is { Length: FingerprintLength } ).Distinct().ToList() ?? [];

    private static string FingerprintOf( string source, int start, int length )
    {
        var first = Math.Max( 0, start - ContextCharacters );
        var last = start + length + Math.Min( ContextCharacters, source.Length - start - length );
        return Convert.ToHexString( SHA256.HashData( Encoding.UTF8.GetBytes( source[ first .. last ] ) ) );
    }
}
