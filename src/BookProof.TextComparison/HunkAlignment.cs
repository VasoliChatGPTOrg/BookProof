namespace Vipl.BookProof.TextComparison;

/// <summary>
/// Text that only one book has can often be cut out at several places with the same result: a lost paragraph with its full stop, or
/// the full stop before it with the paragraph up to its own. A diff takes any of them, and another one when the books differ
/// elsewhere. One rule chooses here, so a difference is shown as its paragraph and keeps the identity that its review decision names.
/// </summary>
internal static class HunkAlignment
{
    /// <summary>
    /// The cut whose ends are most often those of a paragraph or a line. Among those it is the one that begins with a heading, so a new section
    /// under a repeated heading such as "Notes" is its heading with its text, and else the last. It never touches another hunk.
    /// </summary>
    internal static TokenHunk Align( TextProjection before, TextProjection after, TokenHunk hunk, TokenHunk? previous, TokenHunk next )
    {
        if ( hunk.BeforeCount == 0 == ( hunk.AfterCount == 0 ) )
            return hunk;
        var holder = hunk.AfterCount == 0 ? before : after;
        var first = hunk.AfterCount == 0 ? hunk.BeforeIndex : hunk.AfterIndex;
        var count = hunk.BeforeCount + hunk.AfterCount;
        var room = hunk.BeforeIndex - ( previous is null ? 0 : previous.BeforeIndex + previous.BeforeCount + 1 );
        var earliest = 0;
        while ( earliest > - room && Same( first + earliest - 1 ) )
        {
            earliest --;
        }

        var following = next.BeforeIndex - hunk.BeforeIndex - hunk.BeforeCount - ( next.BeforeCount + next.AfterCount == 0 ? 0 : 1 );
        var latest = 0;
        while ( latest < following && Same( first + latest ) )
        {
            latest ++;
        }

        if ( earliest == latest )
            return hunk;
        var shift = Enumerable.Range( earliest, latest - earliest + 1 )
            .OrderByDescending( candidate => Breaks( first + candidate ) )
            .ThenByDescending( candidate => BeginsWithHeading( first + candidate ) )
            .ThenByDescending( candidate => candidate )
            .First();
        return shift == 0 ? hunk : hunk with
        {
            BeforeIndex = hunk.BeforeIndex + shift,
            AfterIndex = hunk.AfterIndex + shift
        };

        // Whether the hunk may move over this token: the text after the hunk goes on as the hunk begins.
        bool Same( int token ) => holder.Tokens[ token ].Key == holder.Tokens[ token + count ].Key;

        bool BeginsWithHeading( int start ) => holder.BeginsHeading( holder.Tokens[ start ].Start );

        int Breaks( int start ) => ( int ) TextGap.At( holder, holder.Tokens[ start ].Start ).Break +
            ( int ) TextGap.At( holder, holder.Tokens[ start + count - 1 ].End ).Break;
    }
}
