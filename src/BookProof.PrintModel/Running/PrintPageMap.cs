using System.Collections.Frozen;
using System.Globalization;
using System.Text.RegularExpressions;

namespace Vipl.BookProof.PrintModel;

/// <summary>How the pages of a numbering range count: in decimal numbers, in lower-case or upper-case Roman numerals, or not at all.</summary>
public enum PrintLabelStyle
{
    None,
    Decimal,
    LowerRoman,
    UpperRoman
}

/// <summary>Where the headers and footers stand across the text area: centered, toward the outer edge of the spread or toward the binding.</summary>
public enum PrintRunningAlignment
{
    Center,
    Outside,
    Inside
}

/// <summary>Which pages a running text variant is for.</summary>
public enum PrintRunningSelector
{
    /// <summary>A page without a line of text: one left blank before a section that starts on a right-hand or left-hand page, or one that holds only pictures.</summary>
    Blank,

    /// <summary>A page on which a section starts: an entry of the first level of the contents.</summary>
    First,

    /// <summary>Every page of one section, counted from one by the entries of the first level of the contents.</summary>
    Section,

    /// <summary>A page at an odd physical position: the first page and every second one after it.</summary>
    Odd,

    /// <summary>A page at an even physical position.</summary>
    Even
}

/// <summary>A range of physical pages, counted from one, with the label of its first page; an open range runs to the last page.</summary>
public sealed record PrintPageNumbering( int FirstPage, int? LastPage, string Prefix, PrintLabelStyle Style, int Start )
{
    public bool Covers( int physicalPage ) => physicalPage >= FirstPage && ( LastPage is null || physicalPage <= LastPage );

    /// <summary>The label of a page of the range: the prefix and the number the page has counted from the start in the style of the range.</summary>
    public string Label( int physicalPage )
    {
        var number = Start + physicalPage - FirstPage;
        return Style switch
        {
            PrintLabelStyle.Decimal => Prefix + number.ToString( CultureInfo.InvariantCulture ),
            PrintLabelStyle.LowerRoman => Prefix + PrintRunningMatter.Roman( number ),
            PrintLabelStyle.UpperRoman => Prefix + PrintRunningMatter.Roman( number ).ToUpperInvariant(),
            _ => ""
        };
    }
}

/// <summary>The header or footer template of the pages a selector names; an empty template leaves those pages without it.</summary>
public sealed record PrintRunningVariant( PrintRunningSelector Selector, int Section, bool Header, string Template );

/// <summary>
/// The advanced running matter of a print profile, its <c>pageMap</c> setting (#590): numbering ranges, header and footer
/// variants and the alignment of the running text, read declaratively. The map is text of statements, one on each line or
/// separated by semicolons; a line that starts with <c>#</c> is a comment. Nothing in it is run, loaded or looked up.
/// <list type="bullet">
/// <item><c>1-4 = i</c>, <c>5 = none</c>, <c>6- = 1</c>, <c>200- = A-1</c>: a range of physical pages counted from one,
/// open at its end with a dash alone, and the label of its first page. A label ends in a decimal number or a Roman
/// numeral, whose case sets the case of the range; what stands before it is a prefix, which must end in something other
/// than a letter before a Roman numeral. <c>none</c> leaves the pages without a label, and so without running text.
/// Ranges do not overlap; pages outside every range keep the numbering of the start, skip and Roman settings.</item>
/// <item><c>first header =</c>, <c>even header = {title}</c>, <c>odd header = {section}</c>, <c>section 2 footer = {page}</c>,
/// <c>blank footer = {page}</c>: a header or footer template for the pages a selector names, with the tokens of
/// <see cref="PrintRunningMatter"/>; an empty template leaves them without it. A blank page carries nothing unless a
/// <c>blank</c> variant says otherwise.</item>
/// <item><c>align = outside</c>: the running text stands at the outer edge of each page (mirrored on facing pages),
/// at the inner edge with <c>inside</c>, or centered.</item>
/// </list>
/// A statement that cannot be read, a range that overlaps an earlier one and a variant an earlier statement already states
/// are left out and listed in <see cref="Problems"/>, so the rest of the map still applies.
/// </summary>
public sealed partial record PrintPageMap( ImmutableArray<PrintPageNumbering> Numbering, ImmutableArray<PrintRunningVariant> Variants, PrintRunningAlignment Alignment,
    ImmutableArray<string> Problems )
{
    /// <summary>The most statements a map holds; the statements after them are not read.</summary>
    public const int MaximumStatements = 200;

    /// <summary>The highest physical page a range names and the highest number a label starts with.</summary>
    public const int MaximumNumber = 99_999;

    /// <summary>The highest number a Roman label starts with: the largest a numeral writes without a bar.</summary>
    public const int MaximumRomanNumber = 3_999;

    private const string None = "none", AlignKeyword = "align", HeaderKeyword = "header", FooterKeyword = "footer", SectionKeyword = "section";

    private const char Comment = '#', Assignment = '=', StatementSeparator = ';';

    private static readonly FrozenDictionary<string, PrintRunningSelector> Selectors = new Dictionary<string, PrintRunningSelector>( StringComparer.OrdinalIgnoreCase )
    {
        [ "blank" ] = PrintRunningSelector.Blank,
        [ "first" ] = PrintRunningSelector.First,
        [ "odd" ] = PrintRunningSelector.Odd,
        [ "even" ] = PrintRunningSelector.Even
    }.ToFrozenDictionary( StringComparer.OrdinalIgnoreCase );

    private static readonly FrozenDictionary<string, PrintRunningAlignment> Alignments = new Dictionary<string, PrintRunningAlignment>( StringComparer.OrdinalIgnoreCase )
    {
        [ "center" ] = PrintRunningAlignment.Center,
        [ "outside" ] = PrintRunningAlignment.Outside,
        [ "inside" ] = PrintRunningAlignment.Inside
    }.ToFrozenDictionary( StringComparer.OrdinalIgnoreCase );

    [ GeneratedRegex( @"^(?<first>\d{1,9})\s*(?:(?<open>-)\s*(?<last>\d{1,9})?)?$" ) ]
    private static partial Regex RangePattern();

    [ GeneratedRegex( @"^(?<prefix>.*?)(?<number>\d{1,9})$" ) ]
    private static partial Regex DecimalLabelPattern();

    [ GeneratedRegex( @"^(?<prefix>.*\P{L})?(?<numeral>[ivxlcdm]+|[IVXLCDM]+)$" ) ]
    private static partial Regex RomanLabelPattern();

    [ GeneratedRegex( @"\s+" ) ]
    private static partial Regex Whitespace();

    /// <summary>The map of a profile that states none.</summary>
    public static PrintPageMap Empty { get; } = new( [], [], PrintRunningAlignment.Center, [] );

    /// <summary>Whether the map numbers any page.</summary>
    public bool Numbers => !Numbering.IsEmpty;

    /// <summary>The label the map gives a page at a zero-based physical position, or null where no range covers it.</summary>
    public string? Label( int pageIndex ) => Numbering.FirstOrDefault( range => range.Covers( pageIndex + 1 ) )?.Label( pageIndex + 1 );

    /// <summary>Whether the map gives a page at a zero-based physical position a decimal number without a prefix, or null where no range covers it.</summary>
    internal bool? CountsInDecimal( int pageIndex ) => Numbering.FirstOrDefault( candidate => candidate.Covers( pageIndex + 1 ) ) is { } range ? range is { Style: PrintLabelStyle.Decimal, Prefix: "" } : null;

    /// <summary>Reads a map; an empty text is <see cref="Empty"/>.</summary>
    public static PrintPageMap Parse( string text )
    {
        ArgumentNullException.ThrowIfNull( text );
        if ( string.IsNullOrWhiteSpace( text ) )
            return Empty;
        var reader = new Reader();
        var lines = text.ReplaceLineEndings( "\n" ).Split( '\n' );
        foreach ( var ( line, lineIndex ) in lines.Select( ( line, index ) => ( line, index ) ) )
        {
            if ( line.TrimStart().StartsWith( Comment ) )
                continue;

            if ( line.Split( StatementSeparator, StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries )
                .Any( statement => !reader.Read( statement, lineIndex + 1 ) ) )
                return reader.Map();
        }

        return reader.Map();
    }

    /// <summary>
    /// The variant a page of the given kind takes for its header or footer, or null where it keeps the template of the
    /// settings. A blank page takes only a blank variant.
    /// </summary>
    internal PrintRunningVariant? Variant( bool header, bool blank, bool opensSection, int sectionNumber, int pageIndex )
    {
        if ( blank )
            return Find( PrintRunningSelector.Blank, true );

        var odd = pageIndex % 2 == 0;
        return Find( PrintRunningSelector.First, opensSection )
            ?? Find( PrintRunningSelector.Section, sectionNumber > 0 )
            ?? Find( PrintRunningSelector.Odd, odd )
            ?? Find( PrintRunningSelector.Even, !odd );

        PrintRunningVariant? Find( PrintRunningSelector selector, bool applies ) => !applies ? null : Variants.FirstOrDefault( variant =>
            variant.Selector == selector && variant.Header == header && ( selector != PrintRunningSelector.Section || variant.Section == sectionNumber ) );
    }

    /// <summary>The statements read so far, the problems found in them and the count of statements against <see cref="MaximumStatements"/>.</summary>
    private sealed class Reader
    {
        private readonly ImmutableArray<PrintPageNumbering>.Builder _numbering = ImmutableArray.CreateBuilder<PrintPageNumbering>();
        private readonly ImmutableArray<PrintRunningVariant>.Builder _variants = ImmutableArray.CreateBuilder<PrintRunningVariant>();
        private readonly ImmutableArray<string>.Builder _problems = ImmutableArray.CreateBuilder<string>();
        private PrintRunningAlignment? _alignment;
        private int _statements;

        internal PrintPageMap Map() => new( _numbering.ToImmutable(), _variants.ToImmutable(), _alignment ?? PrintRunningAlignment.Center, _problems.ToImmutable() );

        /// <summary>Reads one statement of a line; false once the map holds more statements than it may, which ends the reading.</summary>
        internal bool Read( string statement, int line )
        {
            if ( ++ _statements > MaximumStatements )
            {
                _problems.Add( ErrorText.Format( PrintModelText.PrintPageMapTooLong, MaximumStatements ) );
                return false;
            }

            var assignment = statement.IndexOf( Assignment );
            if ( assignment < 0 )
            {
                _problems.Add( ErrorText.Format( PrintModelText.PrintPageMapStatementNotUnderstood, line, statement ) );
                return true;
            }

            var target = Whitespace().Replace( statement[ .. assignment ].Trim(), " " );
            var value = statement[ ( assignment + 1 ) .. ].Trim();
            if ( target.Length > 0 && char.IsAsciiDigit( target[ 0 ] ) )
            {
                ReadRange( target, value, line );
            }
            else if ( target.Equals( AlignKeyword, StringComparison.OrdinalIgnoreCase ) )
            {
                ReadAlignment( value, line, statement );
            }
            else if ( Variant( target, value ) is { } variant )
            {
                AddVariant( variant, line, statement );
            }
            else
            {
                _problems.Add( ErrorText.Format( PrintModelText.PrintPageMapStatementNotUnderstood, line, statement ) );
            }

            return true;
        }

        private void ReadRange( string target, string value, int line )
        {
            var match = RangePattern().Match( target );
            if ( !match.Success || !int.TryParse( match.Groups[ "first" ].Value, CultureInfo.InvariantCulture, out var first ) || first is < 1 or > MaximumNumber )
            {
                _problems.Add( ErrorText.Format( PrintModelText.PrintPageMapRangeNotValid, line, target, MaximumNumber ) );
                return;
            }

            int? last = !match.Groups[ "open" ].Success ? first
                : match.Groups[ "last" ].Success ? int.Parse( match.Groups[ "last" ].Value, CultureInfo.InvariantCulture ) : null;
            if ( last is { } stated && ( stated < first || stated > MaximumNumber ) )
            {
                _problems.Add( ErrorText.Format( PrintModelText.PrintPageMapRangeNotValid, line, target, MaximumNumber ) );
                return;
            }

            if ( FirstLabel( value ) is not var ( prefix, style, start ) )
            {
                _problems.Add( ErrorText.Format( PrintModelText.PrintPageMapLabelNotValid, line, value, MaximumNumber, MaximumRomanNumber ) );
                return;
            }

            var range = new PrintPageNumbering( first, last, prefix, style, start );
            if ( _numbering.Any( earlier => earlier.FirstPage <= ( range.LastPage ?? int.MaxValue ) && range.FirstPage <= ( earlier.LastPage ?? int.MaxValue ) ) )
            {
                _problems.Add( ErrorText.Format( PrintModelText.PrintPageMapRangeOverlaps, line, target ) );
                return;
            }

            _numbering.Add( range );
        }

        private void ReadAlignment( string value, int line, string statement )
        {
            if ( !Alignments.TryGetValue( value, out var alignment ) )
            {
                _problems.Add( ErrorText.Format( PrintModelText.PrintPageMapAlignmentNotValid, line, value ) );
                return;
            }

            if ( _alignment is not null )
            {
                _problems.Add( ErrorText.Format( PrintModelText.PrintPageMapStatementRepeated, line, statement ) );
                return;
            }

            _alignment = alignment;
        }

        private void AddVariant( PrintRunningVariant variant, int line, string statement )
        {
            if ( _variants.Any( earlier => ( earlier.Selector, earlier.Section, earlier.Header ) == ( variant.Selector, variant.Section, variant.Header ) ) )
            {
                _problems.Add( ErrorText.Format( PrintModelText.PrintPageMapStatementRepeated, line, statement ) );
                return;
            }

            _variants.Add( variant );
        }

        /// <summary>A variant from its target, such as <c>odd header</c> or <c>section 2 footer</c>, or null where the target names none.</summary>
        private static PrintRunningVariant? Variant( string target, string template )
        {
            var words = target.Split( ' ' );
            var ( selector, section, part ) = words switch
            {
                [ var name, var which ] when Selectors.TryGetValue( name, out var named ) => ( named, 0, which ),
                [ var name, var number, var which ] when name.Equals( SectionKeyword, StringComparison.OrdinalIgnoreCase )
                    && int.TryParse( number, NumberStyles.None, CultureInfo.InvariantCulture, out var counted ) && counted is >= 1 and <= MaximumNumber
                    => ( PrintRunningSelector.Section, counted, which ),
                _ => ( PrintRunningSelector.Blank, 0, "" )
            };
            var header = part.Equals( HeaderKeyword, StringComparison.OrdinalIgnoreCase );
            return header || part.Equals( FooterKeyword, StringComparison.OrdinalIgnoreCase ) ? new( selector, section, header, template ) : null;
        }

        /// <summary>The prefix, style and starting number of a first page label, or null where the text is none.</summary>
        private static ( string Prefix, PrintLabelStyle Style, int Start )? FirstLabel( string label )
        {
            if ( label.Equals( None, StringComparison.OrdinalIgnoreCase ) )
                return ( "", PrintLabelStyle.None, 0 );

            if ( DecimalLabelPattern().Match( label ) is { Success: true } decimalLabel )
            {
                return int.TryParse( decimalLabel.Groups[ "number" ].Value, CultureInfo.InvariantCulture, out var number ) && number <= MaximumNumber
                    ? ( decimalLabel.Groups[ "prefix" ].Value, PrintLabelStyle.Decimal, number )
                    : null;
            }

            if ( RomanLabelPattern().Match( label ) is not { Success: true } romanLabel )
                return null;

            var numeral = romanLabel.Groups[ "numeral" ].Value;
            var value = RomanValue( numeral.ToLowerInvariant() );
            return value is >= 1 and <= MaximumRomanNumber && PrintRunningMatter.Roman( value ).Equals( numeral, StringComparison.OrdinalIgnoreCase )
                ? ( romanLabel.Groups[ "prefix" ].Value, char.IsUpper( numeral[ 0 ] ) ? PrintLabelStyle.UpperRoman : PrintLabelStyle.LowerRoman, value )
                : null;
        }

        /// <summary>The value of a lower-case Roman numeral read additively and subtractively; only a numeral that writes back the same is accepted.</summary>
        private static int RomanValue( string numeral )
        {
            return Enumerable.Range( 0, numeral.Length ).Aggregate( 0,
                ( total, index ) =>
            {
                var value = Digit( numeral[ index ] );
                return total + ( index + 1 < numeral.Length && Digit( numeral[ index + 1 ] ) > value ? - value : value );
            } );

            static int Digit( char letter ) => letter switch
            {
                'i' => 1,
                'v' => 5,
                'x' => 10,
                'l' => 50,
                'c' => 100,
                'd' => 500,
                _ => 1000
            };
        }
    }
}
