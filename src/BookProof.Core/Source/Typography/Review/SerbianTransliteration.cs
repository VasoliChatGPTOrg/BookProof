using System.Text;
using System.Text.RegularExpressions;

namespace Vipl.BookProof.Core;

public static partial class SerbianTransliteration
{
    private const string CyrillicLetters = "абвгдежзијклљмнњопрстћуфхцчџшђ";
    private static readonly string[] LatinLetters =
    [
        "a",
        "b",
        "v",
        "g",
        "d",
        "e",
        "ž",
        "z",
        "i",
        "j",
        "k",
        "l",
        "lj",
        "m",
        "n",
        "nj",
        "o",
        "p",
        "r",
        "s",
        "t",
        "ć",
        "u",
        "f",
        "h",
        "c",
        "č",
        "dž",
        "š",
        "đ"
    ];

    private static readonly ( string Prefix, int Offset )[] SeparateDigraphs =
    [
        ( "nadživ", 2 ),
        ( "odživ", 1 ),
        ( "podživ", 2 ),
        ( "predživ", 3 ),
        ( "injekc", 1 ),
        ( "konjug", 2 ),
        ( "tanjug", 2 )
    ];

    public static SourceCleanupPreview Preview( string source, int anchor, int active, bool toCyrillic, bool includeUnspecified, CancellationToken ct = default )
    {
        var changes = new List<SourceCleanupChange>();
        foreach ( var group in TypographyText.ReadSelection( source, anchor, active, ct ) )
        {
            if ( !( group.Language.Equals( "sr", StringComparison.OrdinalIgnoreCase ) || group.Language.StartsWith( "sr-", StringComparison.OrdinalIgnoreCase ) ||
                includeUnspecified && group.Language.Length == 0 ) )
                continue;
            foreach ( Match word in Words().Matches( group.Text ) )
            {
                ct.ThrowIfCancellationRequested();
                var changed = toCyrillic ? ToCyrillic( word.Value ) : ToLatin( word.Value );
                if ( changed is not null && changed != word.Value )
                {
                    var ranges = group.Ranges( word.Index, word.Length );
                    AddWord( source, word.Value, changed, ranges, toCyrillic, changes );
                }
            }
        }
        return SourceCleanupPreview.Apply( source, changes, ct );
    }

    private static void AddWord( string source, string original, string changed, ImmutableArray<SourceTextRange> ranges, bool toCyrillic, List<SourceCleanupChange> changes )
    {
        if ( ranges.Length == 1 )
        {
            SourceTextTransform.Replace( source, ranges, changed, ErrorText.SerbianTransliterationChange, changes );
            return;
        }

        // Preserve the exact wrappers of words split across inline tags. If a
        // digraph crosses that boundary, leave it for the reader to handle.
        var originalParts = new List<string>();
        foreach ( var range in ranges )
        {
            originalParts.Add( System.Net.WebUtility.HtmlDecode( source.Substring( range.Offset, range.Length ) ) );
        }
        if ( string.Concat( originalParts ) != original )
            return;
        var offset = 0;
        foreach ( var part in originalParts.Take( originalParts.Count - 1 ) )
        {
            offset += part.Length;
            if ( IsDigraph( original.AsSpan( offset - 1, 2 ) ) )
                return;
        }
        var parts = originalParts.Select( part => toCyrillic ? ToCyrillic( part ) : ToLatin( part ) ).ToArray();
        if ( parts.Any( part => part is null ) || string.Concat( parts ) != changed )
            return;
        for ( var i = 0; i < ranges.Length; i ++ )
        {
            if ( parts[ i ] != originalParts[ i ] )
            {
                SourceTextTransform.Replace( source, [ ranges[ i ] ], parts[ i ]!, ErrorText.SerbianTransliterationChange, changes );
            }
        }
    }

    private static bool IsDigraph( ReadOnlySpan<char> text ) =>
        text.Equals( "dž", StringComparison.OrdinalIgnoreCase ) || text.Equals( "lj", StringComparison.OrdinalIgnoreCase ) || text.Equals( "nj", StringComparison.OrdinalIgnoreCase );

    private static string? ToCyrillic( string original )
    {
        var lower = original.ToLowerInvariant();
        var result = new StringBuilder();
        for ( var offset = 0; offset < lower.Length; )
        {
            var digraph = offset + 1 < lower.Length && IsDigraph( lower.AsSpan( offset, 2 ) ) &&
                !SeparateDigraphs.Any( exception => exception.Offset == offset && lower.StartsWith( exception.Prefix, StringComparison.Ordinal ) );
            var length = digraph ? 2 : 1;
            var index = Array.IndexOf( LatinLetters, lower.Substring( offset, length ) );
            if ( index < 0 )
                return null;
            var letter = CyrillicLetters[ index ];
            result.Append( char.IsUpper( original[ offset ] ) ? char.ToUpperInvariant( letter ) : letter );
            offset += length;
        }
        return result.ToString();
    }

    private static string? ToLatin( string original )
    {
        var result = new StringBuilder();
        var capitals = original.All( char.IsUpper );
        foreach ( var letter in original )
        {
            var index = CyrillicLetters.IndexOf( char.ToLowerInvariant( letter ), StringComparison.Ordinal );
            if ( index < 0 )
                return null;
            var latin = LatinLetters[ index ];
            result.Append( capitals ? latin.ToUpperInvariant() : char.IsUpper( letter ) ? char.ToUpperInvariant( latin[ 0 ] ) + latin[ 1 .. ] : latin );
        }
        return result.ToString();
    }

    [ GeneratedRegex( @"[\p{L}\p{M}\p{N}_]+", RegexOptions.CultureInvariant ) ]
    private static partial Regex Words();
}
