using System.Globalization;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using Vipl.BookProof.BookModel.Localization;

namespace Vipl.BookProof.BookModel;

public sealed record SourceTextRange( int Offset, int Length );

public static partial class SourceText
{
    private const int CancellationPollMask = 4095;

    [ GeneratedRegex( "<[^>]*>" ) ]
    private static partial Regex Tags();

    /// <summary>Source length and rendered UTF-16 width of one entity, CRLF pair or character within the range.</summary>
    public static ( int Length, int Characters ) TextUnitAt( string source, int index, int end )
    {
        var unit = SourceCharacterUnits.At( source, index, end );
        return ( unit.Length, unit.Characters );
    }

    public static SourceSpan ChangedRange( string before, string after )
    {
        var start = 0;
        while ( start < before.Length && start < after.Length && before[ start ] == after[ start ] )
        {
            start ++;
        }

        var suffix = 0;
        while ( suffix < before.Length - start && suffix < after.Length - start && before[ ^ ( suffix + 1 ) ] == after[ ^ ( suffix + 1 ) ] )
        {
            suffix ++;
        }

        return new( start, after.Length - start - suffix );
    }

    public static void ValidateXhtml( string source )
    {
        using var reader = ReadXml( source );
        var document = XDocument.Load( reader );
        if ( document.Root?.Name != XName.Get( HtmlTags.Html, XmlNamespaces.Xhtml ) )
        {
            throw new InvalidDataException( BookModelErrors.EPUBSourceRequiresAnHtmlRootInTheXHTML );
        }
    }

    /// <summary>Appends the decoded text of a source range without markup, with the source range behind every UTF-16 character.</summary>
    public static void Decode( string source, int start, int end, StringBuilder text, ImmutableArray<SourceTextRange>.Builder origins, CancellationToken ct )
    {
        for ( var offset = start; offset < end; )
        {
            ct.ThrowIfCancellationRequested();
            var unit = SourceCharacterUnits.At( source, offset, end );
            if ( unit.Decoded is { } decoded )
            {
                text.Append( decoded );
            }
            else
            {
                text.Append( source[ offset ] );
            }
            for ( var index = 0; index < unit.Characters; index ++ )
            {
                origins.Add( new( offset, unit.Length ) );
            }
            offset += unit.Length;
        }
    }

    /// <summary>The DOM text of a source range: markup removed and character references decoded.</summary>
    public static string Visible( string source, int start, int end ) => WebUtility.HtmlDecode( Tags().Replace( source[ start .. end ], "" ) );

    public static bool SplitsSurrogate( string source, int offset ) => offset > 0 && offset < source.Length
        && char.IsHighSurrogate( source[ offset - 1 ] ) && char.IsLowSurrogate( source[ offset ] );

    public static int LineEnd( string source, int[] starts, int index )
    {
        var end = index + 1 < starts.Length ? starts[ index + 1 ] : source.Length;
        while ( end > starts[ index ] && source[ end - 1 ] is '\r' or '\n' )
        {
            end --;
        }

        return end;
    }

    public static ( int Line, int Column ) CoordinatesAt( int[] starts, int offset )
    {
        var index = Array.BinarySearch( starts, offset );
        if ( index < 0 )
        {
            index = ~ index - 1;
        }

        return ( index + 1, offset - starts[ index ] + 1 );
    }

    public static string ApplyEdits( string source, IEnumerable<( int Start, int Length, string Text )> ordered, CancellationToken cancellationToken = default )
    {
        var updated = Splice( source, ordered, cancellationToken );
        ValidateXhtml( updated );
        return updated;
    }

    public static string Splice( string source, IEnumerable<( int Start, int Length, string Text )> ordered, CancellationToken cancellationToken = default )
    {
        cancellationToken.ThrowIfCancellationRequested();
        var result = new StringBuilder( source.Length );
        var consumed = 0;
        foreach ( var ( start, length, text ) in ordered )
        {
            cancellationToken.ThrowIfCancellationRequested();
            result.Append( source.AsSpan( consumed, start - consumed ) ).Append( text );
            consumed = start + length;
        }
        result.Append( source.AsSpan( consumed ) );
        return result.ToString();
    }

    /// <summary>Reads XHTML without processing its DTD or resolving external resources; HTML named references are declared from a fixed table (#690).</summary>
    public static XmlReader ReadXml( string source ) => HtmlNamedEntities.Read( source, new()
    {
        DtdProcessing = DtdProcessing.Ignore,
        XmlResolver = null
    } );

    public static int[] LineStarts( string source, CancellationToken ct = default )
    {
        List<int> lines = [ 0 ];
        for ( var index = 0; index < source.Length; index ++ )
        {
            if ( ( index & CancellationPollMask ) == 0 )
            {
                ct.ThrowIfCancellationRequested();
            }

            switch ( source[ index ] )
            {
                case '\r':
                    if ( index + 1 < source.Length && source[ index + 1 ] == '\n' )
                    {
                        index ++;
                    }

                    lines.Add( index + 1 );
                    break;
                case '\n':
                    lines.Add( index + 1 );
                    break;
            }
        }
        return [ .. lines ];
    }

    /// <summary>Whether the range neither starts nor ends inside a word; transform rules share this definition of a word.</summary>
    public static bool WholeWord( string source, int offset, int length )
    {
        var before = offset - 1;
        if ( SplitsSurrogate( source, before ) )
        {
            before --;
        }

        return !WordAt( source, before ) && !WordAt( source, offset + length );
    }

    private static bool WordAt( string source, int offset )
    {
        if ( offset < 0 || offset >= source.Length )
            return false;
        if ( source[ offset ] == '_' )
            return true;
        if ( !Rune.TryGetRuneAt( source, offset, out var rune ) )
            return false;
        return Rune.GetUnicodeCategory( rune ) is UnicodeCategory.UppercaseLetter or UnicodeCategory.LowercaseLetter or UnicodeCategory.TitlecaseLetter or UnicodeCategory.ModifierLetter or UnicodeCategory.OtherLetter
            or UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark or UnicodeCategory.EnclosingMark or UnicodeCategory.DecimalDigitNumber or UnicodeCategory.LetterNumber or UnicodeCategory.OtherNumber;
    }
}
