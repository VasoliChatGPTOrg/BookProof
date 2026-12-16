using System.Net;
using System.Text.RegularExpressions;

namespace Vipl.BookProof.Proofing;

/// <summary>
/// The reader's text around a proofing finding and the finding's line and column in its source. Markup is left out of the
/// three parts, so the context reads as the book does; the line and column locate the finding in the Code view.
/// </summary>
public sealed partial record ProofingFindingContext( string Before, string Match, string After, int Line, int Column )
{
    /// <summary>The most visible characters shown on each side of a finding.</summary>
    public const int ContextCharacters = 48;

    /// <summary>The source characters read on each side, enough for the visible context when markup is dense.</summary>
    private const int SourceWindow = ContextCharacters * 8;

    [ GeneratedRegex( "<[^>]*>", RegexOptions.CultureInvariant ) ]
    private static partial Regex Markup();

    [ GeneratedRegex( @"\s+", RegexOptions.CultureInvariant ) ]
    private static partial Regex Whitespace();

    /// <summary>The context of <paramref name="range"/> in <paramref name="source"/>, or null when the range is outside the source.</summary>
    public static ProofingFindingContext? Of( string source, SourceTextRange range )
    {
        if ( range.Offset < 0 || range.Length < 0 || range.Offset > source.Length - range.Length )
            return null;

        var end = range.Offset + range.Length;
        var ( line, column ) = SourceText.CoordinatesAt( SourceText.LineStarts( source ), range.Offset );
        var before = Visible( OutsideOpenTag( source[ Math.Max( 0, range.Offset - SourceWindow ) .. range.Offset ], leading: true ) );
        var after = Visible( OutsideOpenTag( source[ end .. Math.Min( source.Length, end + SourceWindow ) ], leading: false ) );
        return new(
            before.Length > ContextCharacters ? before[ ^ ContextCharacters .. ] : before,
            Visible( source[ range.Offset .. end ] ).Trim(),
            after.Length > ContextCharacters ? after[ .. ContextCharacters ] : after,
            line,
            column );
    }

    /// <summary>Drops a tag the window cuts through: the text up to its end at the start, or from its start at the end.</summary>
    private static string OutsideOpenTag( string window, bool leading )
    {
        if ( leading )
        {
            var close = window.IndexOf( '>' );
            return close >= 0 && window.IndexOf( '<' ) is var open && ( open < 0 || open > close ) ? window[ ( close + 1 ) .. ] : window;
        }

        var start = window.LastIndexOf( '<' );
        return start >= 0 && window.IndexOf( '>', start ) < 0 ? window[ .. start ] : window;
    }

    /// <summary>The text of a source fragment; a tag reads as a space so that adjacent blocks keep their words apart.</summary>
    private static string Visible( string source ) => Whitespace().Replace( WebUtility.HtmlDecode( Markup().Replace( source, " " ) ), " " );
}
