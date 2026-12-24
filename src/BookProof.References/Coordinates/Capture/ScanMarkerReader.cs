using System.Globalization;
using System.Text.RegularExpressions;

namespace Vipl.BookProof.References;

/// <summary>How a scheme's labels are found in a scan's text layer.</summary>
public enum ScanMarkerMode
{
    /// <summary>The scheme's labels start with a prefix and are read where they stand in the text, as Kant's A51 and B75 in a margin.</summary>
    Inline,

    /// <summary>The scheme has one unprefixed level: its label is the page number printed in the page's first or last line.</summary>
    PrintedPage,

    /// <summary>Unprefixed multi-level labels (Stephanus 514a) cannot be told apart from ordinary numbers; they are assigned by hand.</summary>
    Unsupported
}

/// <summary>
/// A label read from one physical page of a scan (#607). Evidence is the exact text read, null for an inferred label; PrintedPage the
/// page number printed on that page as read, or null when none was found. Alternatives are other readings of an uncertain marker:
/// OCR confusions with several digits, or a header and footer that print different page numbers. Context is the words that follow
/// the marker on the page, by which it is placed in the revision; Offset its position in the page text. Region is the rectangle of the
/// page image where the evidence stands (#686), which <see cref="ScanMarkerRegions"/> gives a marker of a page read by OCR.
/// </summary>
public sealed record ScanMarker( string Scheme, int PdfPage, ReferenceLabel Label, ReferenceCertainty Certainty )
{
    public ImmutableArray<ReferenceLabel> Alternatives { get; init; } = [];
    public string? Evidence { get; init; }
    public string? PrintedPage { get; init; }
    public string Context { get; init; } = "";
    public int Offset { get; init; }
    public ReferenceScanRegion? Region { get; init; }

    public IEnumerable<ReferenceLabel> Readings() => Alternatives.Prepend( Label );
}

/// <summary>The markers of one scheme in a scan, in page and text order, and how they were found.</summary>
public sealed record ScanMarkerReading( ScanMarkerMode Mode, ImmutableArray<ScanMarker> Markers );

/// <summary>
/// Reads the markers of a reference scheme from a scan's text layer (#607). Nothing in the scan is changed, guessed into the book or
/// repaired silently: an OCR misread keeps its exact evidence, competing readings stay alternatives, and a page whose number is not
/// printed gets an inferred label only between two observed pages whose numbers advance exactly with the physical pages, so plates,
/// missing and nonconsecutive pages remain without a label.
/// </summary>
public static partial class ScanMarkerReader
{
    /// <summary>The words after a marker that place it in the revision.</summary>
    private const int ContextWords = 8;

    /// <summary>A misread value expands to at most this many readings; the rest of an unreadable value is not enumerated.</summary>
    private const int MaximumReadings = 8;

    /// <summary>A word this short before a number is taken for the prefix of another marker, not for text.</summary>
    private const int MarkerPrefixLength = 2;

    /// <summary>A printed page number is a short token; a longer one is running text.</summary>
    private const int MaximumPrintedPageLength = 12;

    [ GeneratedRegex( "­\\s+" ) ]
    private static partial Regex HyphenatedLineBreak();

    /// <summary>
    /// A hyphen between a letter at the end of a line and a small letter at the start of the next, as an OCR engine writes a broken word (#428):
    /// the hyphen, the not sign some engines read for it and the double hyphen of Fraktur; or a soft hyphen, as a PDF text layer has it. It can also belong to the word itself.
    /// </summary>
    [ GeneratedRegex( @"(?<=\p{L})[-\u2010\u00AC\u2E17\u00AD][ \t]*(\r\n|\r|\n)\s*(?=\p{Ll})" ) ]
    private static partial Regex BrokenWord();

    [ GeneratedRegex( "^[ivxlcdm]+$", RegexOptions.IgnoreCase ) ]
    private static partial Regex RomanNumeral();

    public static ScanMarkerMode ModeOf( ReferenceScheme scheme ) => scheme.Levels switch
    {
        [ { Prefix: var prefix }, .. ] when prefix.Trim().Length > 0 => ScanMarkerMode.Inline,
        [ { Kind: ReferenceLevelKind.Number or ReferenceLevelKind.Text } ] => ScanMarkerMode.PrintedPage,
        _ => ScanMarkerMode.Unsupported
    };

    public static ScanMarkerReading Read( PdfTextLayer layer, ReferenceScheme scheme, CancellationToken ct = default )
    {
        ArgumentNullException.ThrowIfNull( layer );
        ArgumentNullException.ThrowIfNull( scheme );
        var mode = ModeOf( scheme );
        if ( mode == ScanMarkerMode.Unsupported )
            return new( mode, [] );

        List<ScanMarker> markers = [];
        for ( var index = 0; index < layer.Pages.Length; index ++ )
        {
            ct.ThrowIfCancellationRequested();
            var page = ReadPage( index + 1, layer.Pages[ index ] );
            if ( mode == ScanMarkerMode.Inline )
            {
                markers.AddRange( InlineMarkers( page, scheme ) );
            }
            else if ( PrintedMarker( page, scheme ) is { } printed )
            {
                markers.Add( printed );
            }
        }

        var ranked = Ranked( markers, scheme );
        return new( mode, mode == ScanMarkerMode.PrintedPage ? WithInferred( ranked, layer, scheme ) : ranked );
    }

    /// <summary>The digits an OCR engine commonly prints as this character, most likely first, or null for a character it does not confuse.</summary>
    private static string? DigitReadings( char character ) => character switch
    {
        'l' or 'I' or '|' or 'i' => "1",
        'O' or 'o' or 'D' => "0",
        'S' => "58",
        's' => "5",
        'Z' => "27",
        'z' => "2",
        'B' => "83",
        'G' or 'b' => "6",
        'g' => "98",
        'q' => "9",
        'T' => "7",
        _ => null
    };

    /// <summary>The page's lines and words, read once.</summary>
    private sealed class ScanPage( int number, string text )
    {
        internal int Number => number;

        internal string Text => text;

        private string[] Lines { get; } = [ .. text.Split( [ "\r\n", "\n", "\r" ], StringSplitOptions.None )
            .Select( line => line.Trim() )
            .Where( line => line.Length > 0 ) ];

        /// <summary>The page numbers printed as the first and the last line, or as the outer token of a running head.</summary>
        internal ( string? Header, string? Footer ) Printed()
        {
            if ( Lines.Length == 0 )
                return ( null, null );
            var header = PageToken( Lines[ 0 ], true );
            var footer = Lines.Length > 1 ? PageToken( Lines[ ^ 1 ], false ) : null;
            return ( header, footer );
        }

        /// <summary>The page text without the lines that print its number, from which a printed-page marker takes its context.</summary>
        internal string Body()
        {
            var ( header, footer ) = Printed();
            var lines = Lines.AsEnumerable();
            lines = header is null ? lines : lines.Skip( 1 );
            lines = footer is null ? lines : lines.SkipLast( 1 );
            return string.Join( " ", lines );
        }
    }

    /// <summary>
    /// A whole line that is a page number, or in a header the first or last token of a running head when it is a decimal number; a last
    /// line that only starts with a number is a footnote, not a page number.
    /// </summary>
    private static string? PageToken( string line, bool header )
    {
        if ( IsPageToken( line ) )
            return line;
        if ( !header )
            return null;

        var tokens = line.Split( ' ', StringSplitOptions.RemoveEmptyEntries );
        return tokens.Length > 1 && new[] { tokens[ 0 ], tokens[ ^ 1 ] }.FirstOrDefault( token => token.Length <= MaximumPrintedPageLength && token.All( char.IsAsciiDigit ) ) is { } number
            ? number
            : null;
    }

    private static bool IsPageToken( string token ) => token.Length <= MaximumPrintedPageLength && ( RomanNumeral().IsMatch( token ) ||
        token.Any( char.IsAsciiDigit ) && token.All( character => char.IsAsciiDigit( character ) || DigitReadings( character ) is not null ) );

    /// <summary>The decimal readings of a number written with possible OCR confusions, most likely first.</summary>
    private static List<string> NumberReadings( string written )
    {
        List<string> empty = [ "" ];
        return written.Aggregate( empty,
            ( readings, character ) =>
        {
            var options = char.IsAsciiDigit( character ) ? character.ToString() : DigitReadings( character ) ?? "";
            return [ .. readings.SelectMany( reading => options.Select( option => reading + option ) ).Take( MaximumReadings ) ];
        } );
    }

    private static IEnumerable<ScanMarker> InlineMarkers( ScanPage page, ReferenceScheme scheme )
    {
        var text = page.Text;
        var prefix = scheme.Levels[ 0 ].Prefix;
        var printed = page.Printed();
        for ( var at = text.IndexOf( prefix, StringComparison.Ordinal ); at >= 0; at = text.IndexOf( prefix, at + 1, StringComparison.Ordinal ) )
        {
            if ( at > 0 && char.IsLetterOrDigit( text[ at - 1 ] ) || ReadLabel( text, at, scheme ) is not { } read )
                continue;

            yield return new( scheme.Id, page.Number, read.Readings[ 0 ], ReferenceCertainty.Observed )
            {
                Alternatives = [ .. read.Readings.Skip( 1 ) ],
                Evidence = text[ at .. read.End ],
                PrintedPage = printed.Header ?? printed.Footer,
                Context = Words( text[ read.End .. ] ),
                Offset = at
            };
        }
    }

    /// <summary>
    /// Reads a label written from <paramref name="at"/>, allowing one space after a prefix and OCR confusions in numbers. A label may stop
    /// after any level; it must end at the end of a word. Null when no accepted label is written there.
    /// </summary>
    private static ( List<ReferenceLabel> Readings, int End )? ReadLabel( string text, int at, ReferenceScheme scheme )
    {
        List<List<string>> levels = [];
        var position = at;
        for ( var index = 0; index < scheme.Levels.Length; index ++ )
        {
            var level = scheme.Levels[ index ];
            var start = position;
            if ( !text.AsSpan( position ).StartsWith( level.Prefix, StringComparison.Ordinal ) )
                break;

            position += level.Prefix.Length;
            if ( level.Prefix.Length > 0 && !char.IsWhiteSpace( level.Prefix[ ^ 1 ] ) && position < text.Length - 1 && text[ position ] == ' ' && text[ position + 1 ] != ' ' )
            {
                position ++;
            }

            var next = index + 1 < scheme.Levels.Length ? scheme.Levels[ index + 1 ].Prefix : null;
            if ( LevelValue( text, position, level, next ) is not { } value )
            {
                position = start;
                break;
            }

            levels.Add( value.Readings );
            position = value.End;
        }

        if ( levels.Count == 0 || position < text.Length && char.IsLetterOrDigit( text[ position ] ) )
            return null;

        List<ReferenceLabel> empty = [ new( [] ) ];
        var labels = levels.Aggregate( empty,
            ( readings, values ) =>
            [ .. readings.SelectMany( label => values.Select( value => new ReferenceLabel( label.Values.Add( value ) ) ) ).Take( MaximumReadings ) ] );

        List<ReferenceLabel> accepted = [ .. labels.Where( scheme.Accepts ).Distinct() ];
        return accepted.Count == 0 ? null : ( accepted, position );
    }

    private static ( List<string> Readings, int End )? LevelValue( string text, int position, ReferenceLevel level, string? nextPrefix )
    {
        var end = position;
        switch ( level.Kind )
        {
            case ReferenceLevelKind.Number:
                while ( end < text.Length && ( char.IsAsciiDigit( text[ end ] ) || DigitReadings( text[ end ] ) is not null ) )
                {
                    end ++;
                }

                // A value needs one real digit, so words after a prefix (A lot, B is) are not read as numbers.
                var written = text[ position .. end ];
                return written.Any( char.IsAsciiDigit ) ? ( NumberReadings( written ), end ) : null;
            case ReferenceLevelKind.Enumeration:
                var value = level.Values
                    .Where( candidate => text.AsSpan( position ).StartsWith( candidate, StringComparison.Ordinal ) )
                    .MaxBy( candidate => candidate.Length );
                return value is null ? null : ( [ value ], position + value.Length );
            case ReferenceLevelKind.Text:
            default:
                while ( end < text.Length && !char.IsWhiteSpace( text[ end ] ) && ( string.IsNullOrEmpty( nextPrefix ) || !text.AsSpan( end ).StartsWith( nextPrefix, StringComparison.Ordinal ) ) )
                {
                    end ++;
                }

                return end > position ? ( [ text[ position .. end ] ], end ) : null;
        }
    }

    /// <summary>
    /// The page's printed number as a marker of a single-level scheme. When the header and the footer print different numbers both are
    /// kept: the header's reading is the label, the footer's an alternative, and the evidence states both.
    /// </summary>
    private static ScanMarker? PrintedMarker( ScanPage page, ReferenceScheme scheme )
    {
        var ( header, footer ) = page.Printed();
        var written = new[] { header, footer }.OfType<string>().ToArray();
        List<ReferenceLabel> readings = [ .. written
            .SelectMany( token => PageReadings( token, scheme.Levels[ 0 ] ) )
            .Select( value => new ReferenceLabel( [ value ] ) )
            .Where( scheme.Accepts )
            .Distinct() ];
        if ( readings.Count == 0 )
            return null;

        var conflicting = written.Length == 2 && PageReadings( written[ 0 ], scheme.Levels[ 0 ] ).FirstOrDefault() != PageReadings( written[ 1 ], scheme.Levels[ 0 ] ).FirstOrDefault();
        var evidence = conflicting ? string.Join( " | ", written ) : written[ 0 ];
        return new( scheme.Id, page.Number, readings[ 0 ], ReferenceCertainty.Observed )
        {
            Alternatives = [ .. readings.Skip( 1 ) ],
            Evidence = evidence,
            PrintedPage = evidence,
            Context = Words( page.Body() )
        };
    }

    /// <summary>A Roman page number as printed; a decimal one with its OCR readings.</summary>
    private static IEnumerable<string> PageReadings( string token, ReferenceLevel level ) => RomanNumeral().IsMatch( token ) && !token.Any( char.IsAsciiDigit )
        ? level.Kind == ReferenceLevelKind.Text ? [ token ] : []
        : NumberReadings( token );

    /// <summary>
    /// Puts first the reading of an uncertain marker that alone lies between the nearest certain markers before and after it; every
    /// other reading stays an alternative. Markers whose readings cannot be ordered keep their order of reading.
    /// </summary>
    private static ImmutableArray<ScanMarker> Ranked( List<ScanMarker> markers, ReferenceScheme scheme )
    {
        var certain = markers.Select( marker => marker.Alternatives.IsEmpty ).ToArray();
        return [ .. markers.Select( ( marker, index ) =>
        {
            if ( certain[ index ] )
                return marker;

            var previous = Enumerable.Range( 0, index ).Reverse().Where( other => certain[ other ] ).Select( other => markers[ other ].Label ).FirstOrDefault();
            var next = Enumerable.Range( index + 1, markers.Count - index - 1 ).Where( other => certain[ other ] ).Select( other => markers[ other ].Label ).FirstOrDefault();
            List<ReferenceLabel> fitting = [ .. marker.Readings().Where( reading =>
                ( previous is null || scheme.Compare( previous, reading ) < 0 ) && ( next is null || scheme.Compare( reading, next ) < 0 ) ) ];
            if ( fitting.Count != 1 || fitting[ 0 ] == marker.Label )
                return marker;

            return marker with
            {
                Label = fitting[ 0 ],
                Alternatives = [ .. marker.Readings().Where( reading => reading != fitting[ 0 ] ) ]
            };
        } ) ];
    }

    /// <summary>
    /// Adds inferred labels for pages that print no number between two certain decimal page numbers that advance exactly as the
    /// physical pages do; any other gap is left without labels.
    /// </summary>
    private static ImmutableArray<ScanMarker> WithInferred( ImmutableArray<ScanMarker> markers, PdfTextLayer layer, ReferenceScheme scheme )
    {
        var result = markers.ToBuilder();
        for ( var index = 0; index + 1 < markers.Length; index ++ )
        {
            var ( before, after ) = ( markers[ index ], markers[ index + 1 ] );
            var gap = after.PdfPage - before.PdfPage;
            if ( gap < 2 || !before.Alternatives.IsEmpty || !after.Alternatives.IsEmpty || Decimal( before ) is not { } first || Decimal( after ) is not { } last || last - first != gap )
                continue;

            for ( var page = before.PdfPage + 1; page < after.PdfPage; page ++ )
            {
                var label = new ReferenceLabel( [ ( first + page - before.PdfPage ).ToString( CultureInfo.InvariantCulture ) ] );
                if ( scheme.Accepts( label ) )
                {
                    result.Add( new( scheme.Id, page, label, ReferenceCertainty.Inferred )
                    {
                        Context = Words( ReadPage( page, layer.Pages[ page - 1 ] ).Body() )
                    } );
                }
            }
        }

        return [ .. result.OrderBy( marker => marker.PdfPage ) ];

        static long? Decimal( ScanMarker marker ) => long.TryParse( marker.Label.Values[ 0 ], NumberStyles.None, CultureInfo.InvariantCulture, out var value ) ? value : null;
    }

    /// <summary>
    /// The page with its broken words joined. The marked breaks have no space after them, so the second replacement leaves them; it removes the
    /// other soft hyphens at line ends, as within a number.
    /// </summary>
    private static ScanPage ReadPage( int number, string? text ) =>
        new( number, HyphenatedLineBreak().Replace( BrokenWord().Replace( text ?? "", ScanMarkerPlacements.WordBreak.ToString() ), "" ) );

    /// <summary>
    /// The first <see cref="ContextWords"/> words of a text, separated by single spaces, after the markers that stand directly before it:
    /// the B75 that follows A51 in a margin, written as one word with a digit or as a short prefix before a number. A word broken at the end
    /// of a line counts once and keeps a soft hyphen at the break.
    /// </summary>
    internal static string Words( string text )
    {
        string[] words = [ .. ScanMarkerPlacements.ContextWord().Matches( text ).Select( match => match.Value ) ];
        var first = 0;
        while ( first < words.Length && ( words[ first ].Any( char.IsAsciiDigit ) ||
            words[ first ].Length <= MarkerPrefixLength && first + 1 < words.Length && char.IsAsciiDigit( words[ first + 1 ][ 0 ] ) ) )
        {
            first ++;
        }

        return string.Join( " ", words.Skip( first ).Take( ContextWords ) );
    }
}
