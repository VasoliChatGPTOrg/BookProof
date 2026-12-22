using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Vipl.BookProof.PrintSetup;

/// <summary>
/// One side of a change as a row shows it: an excerpt of its blocks around the first difference from the other side, and the ranges
/// of the excerpt that differ, in whole words. Blocks are separated by a paragraph mark, and a no-break space that differs, which
/// looks like any other, is named.
/// </summary>
public readonly partial record struct PrintChangeText( string Text, ImmutableArray<Range> Changed )
{
    /// <summary>The most characters of a side that a row shows, and how many of them stand before the first difference.</summary>
    public const int ExcerptCharacters = 220, ContextCharacters = 40;

    /// <summary>How many characters behind the first difference are compared: enough that a cut on the other side changes nothing that is shown.</summary>
    private const int ComparedCharacters = 2 * ExcerptCharacters;

    /// <summary>From here on the scripts are written without spaces, so each of their characters is compared on its own.</summary>
    private const char FirstIdeograph = '\u2E80';

    private const string BlockSeparator = " ¶ ", Ellipsis = "…";

    /// <summary>The excerpts of both sides, cut at the same place where they begin alike.</summary>
    public static ( PrintChangeText Before, PrintChangeText After ) Of( PrintPreparationChange change )
    {
        ArgumentNullException.ThrowIfNull( change );
        var ( before, after ) = ( Joined( change.Before ), Joined( change.After ) );
        var start = before.AsSpan().CommonPrefixLength( after );
        while ( start > 0 && ( ContinuesWord( before, start ) || ContinuesWord( after, start ) ) )
        {
            start --;
        }

        var ( removed, added ) = Differences( before, Words( before, start ), after, Words( after, start ) );
        return ( Excerpt( before, start, removed ), Excerpt( after, start, added ) );
    }

    private static string Joined( ImmutableArray<PrintPreparedBlock> blocks ) => string.Join( BlockSeparator, blocks.Select( block => block.Markup + block.Text ) );

    /// <summary>Whether the character at an index belongs to the one before it: the second half of a surrogate pair, or a mark on a letter.</summary>
    private static bool ContinuesCharacter( string text, int index ) => index < text.Length
        && ( char.IsLowSurrogate( text[ index ] )
        || CharUnicodeInfo.GetUnicodeCategory( text, index ) is UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark or UnicodeCategory.EnclosingMark );

    /// <summary>Whether no word begins at an index: it stands inside a character, or between two letters or digits.</summary>
    private static bool ContinuesWord( string text, int index ) => ContinuesCharacter( text, index )
        || index > 0 && index < text.Length && InWord( text, index ) && InWord( text, CharacterStart( text, index - 1 ) );

    private static bool InWord( string text, int index ) => text[ index ] < FirstIdeograph && char.IsLetterOrDigit( text, index );

    /// <summary>The words from an index on, and every other character between them on its own.</summary>
    private static List<Range> Words( string text, int start )
    {
        var words = new List<Range>();
        for ( var limit = Math.Min( start + ComparedCharacters, text.Length ); start < limit; start = words[ ^ 1 ].End.Value )
        {
            var end = start + 1;
            while ( ContinuesWord( text, end ) )
            {
                end ++;
            }

            words.Add( start .. end );
        }

        return words;
    }

    /// <summary>The words of each side that are not in the longest sequence of words both have.</summary>
    private static ( List<Range> Removed, List<Range> Added ) Differences( string before, List<Range> left, string after, List<Range> right )
    {
        var common = new int[ left.Count + 1, right.Count + 1 ];
        for ( var i = left.Count - 1; i >= 0; i -- )
        {
            for ( var j = right.Count - 1; j >= 0; j -- )
            {
                common[ i, j ] = Same( i, j ) ? common[ i + 1, j + 1 ] + 1 : Math.Max( common[ i + 1, j ], common[ i, j + 1 ] );
            }
        }

        var ( removed, added ) = ( new List<Range>(), new List<Range>() );
        for ( var ( i, j ) = ( 0, 0 ); i < left.Count || j < right.Count; )
        {
            if ( Same( i, j ) )
            {
                i ++;
                j ++;
            }
            else if ( j == right.Count || i < left.Count && common[ i + 1, j ] >= common[ i, j + 1 ] )
            {
                removed.Add( left[ i ++ ] );
            }
            else
            {
                added.Add( right[ j ++ ] );
            }
        }

        return ( removed, added );

        bool Same( int i, int j ) => i < left.Count && j < right.Count && before.AsSpan( left[ i ] ).SequenceEqual( after.AsSpan( right[ j ] ) );
    }

    private static PrintChangeText Excerpt( string text, int start, List<Range> different )
    {
        var from = Math.Max( start - ContextCharacters, 0 );
        while ( from > 0 && from < start && ( ContinuesWord( text, from ) || char.IsWhiteSpace( text[ from ] ) ) )
        {
            from ++;
        }

        var to = CharacterStart( text, Math.Min( from + ExcerptCharacters, text.Length ) );
        var shown = new StringBuilder( from > 0 ? Ellipsis : "" );
        var changed = ImmutableArray.CreateBuilder<Range>();
        foreach ( var range in Together( text, different.TakeWhile( word => word.Start.Value < to ) ) )
        {
            shown.Append( text, from, range.Start.Value - from );
            from = Math.Min( range.End.Value, to );
            var place = shown.Length;
            shown.Append( NonbreakingSpaces.Replace( text[ range.Start .. from ], NameOfSpaces ) );
            changed.Add( place .. shown.Length );
        }

        shown.Append( text, from, to - from ).Append( to < text.Length ? Ellipsis : "" );
        return new( shown.ToString(), changed.ToImmutable() );
    }

    /// <summary>Changed words with nothing but white space between them, as one change.</summary>
    private static List<Range> Together( string text, IEnumerable<Range> words )
    {
        var together = new List<Range>();
        foreach ( var word in words )
        {
            if ( together is [ .., var last ] && text.AsSpan( last.End.Value .. word.Start.Value ).IsWhiteSpace() )
            {
                together[ ^ 1 ] = last.Start .. word.End;
            }
            else
            {
                together.Add( word );
            }
        }

        return together;
    }

    private static string NameOfSpaces( Match spaces ) => spaces.Length == 1 ? ControlsText.NonbreakingSpaceMarker : ControlsText.Format( PrintSetupText.PrintChangesSpaces, spaces.Length );

    private static int CharacterStart( string text, int index )
    {
        while ( index > 0 && ContinuesCharacter( text, index ) )
        {
            index --;
        }

        return index;
    }

    [ GeneratedRegex( "\\u00A0+" ) ]
    private static partial Regex NonbreakingSpaces { get; }
}
