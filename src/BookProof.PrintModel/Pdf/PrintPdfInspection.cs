using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Vipl.BookProof.PrintModel;

/// <summary>A box of a PDF page in points, as the file states it: left, bottom, right and top.</summary>
public readonly record struct PrintPdfBox( double Left, double Bottom, double Right, double Top )
{
    public double Width => Math.Abs( Right - Left );

    public double Height => Math.Abs( Top - Bottom );
}

/// <summary>One page of a written PDF (#596): its media box and, where the file states them, its trim and bleed boxes.</summary>
public sealed record PrintPdfPage( int Index, PrintPdfBox Media, PrintPdfBox? Trim, PrintPdfBox? Bleed )
{
    /// <summary>The box a viewer shows and a printer prints, where the file states one: the page without its bleed (#688).</summary>
    public PrintPdfBox? Crop { get; init; }

    /// <summary>The page as it is shown and printed: its crop box, or all of its media.</summary>
    public PrintPdfBox Shown => Crop ?? Media;
}

/// <summary>A font of a written PDF (#596): its name, its PDF type, whether its program is in the file and whether only a subset of it is.</summary>
public sealed record PrintPdfFont( string Name, string Type, bool Embedded, bool Subset );

/// <summary>
/// One placement of an image on a page of a written PDF (#596): the image object, its pixels, how it is encoded and the
/// size it is drawn at in points. <see cref="Resolution"/> is the pixels per inch it prints at, the lower of its two axes.
/// </summary>
public sealed record PrintPdfImage( int PageIndex, int Object, int PixelWidth, int PixelHeight, string Encoding, double WidthPoints, double HeightPoints )
{
    public const double PointsPerInch = 72;

    public double Resolution => Math.Min( PixelWidth / Math.Max( WidthPoints / PointsPerInch, double.Epsilon ), PixelHeight / Math.Max( HeightPoints / PointsPerInch, double.Epsilon ) );
}

/// <summary>
/// The logical structure of a written PDF (#596): whether it has a structure tree and says it is marked, its structure
/// elements by type, and what an accessibility check reads from them: figures without alternative text, tables without
/// a header cell and headings that skip a level. The language and whether a viewer shows the title come from the catalog.
/// </summary>
public sealed record PrintPdfStructure( bool HasStructureTree, bool Marked, ImmutableDictionary<string, int> Elements, int FiguresWithoutAlternativeText, int TablesWithoutHeaders, int SkippedHeadingLevels,
    string Language, bool DisplaysTitle )
{
    public int ElementCount => Elements.Values.Sum();
}

/// <summary>
/// The conformance a written PDF claims in its XMP metadata (#596): the PDF/A part and level, such as <c>2B</c>, and the
/// PDF/UA part; null where it claims none. A claim is only what the file says of itself, not a validation.
/// </summary>
public sealed record PrintPdfClaims( string? PdfA, int? PdfUa, bool HasXmpMetadata, bool HasOutputIntent );

/// <summary>
/// What a written PDF actually holds (#596), read back from its bytes independently of the engine that wrote it: its
/// pages with their boxes, its fonts, where each image is drawn at what resolution, its logical structure and the
/// conformance it claims. The preflight and the diagnostics state these instead of what the settings asked for.
/// </summary>
public sealed partial record PrintPdfInspection( ImmutableArray<PrintPdfPage> Pages, ImmutableArray<PrintPdfFont> Fonts, ImmutableArray<PrintPdfImage> Images, PrintPdfStructure Structure, PrintPdfClaims Claims )
{
    /// <summary>The deepest nesting of page trees and form drawings followed; deeper input is malformed or hostile.</summary>
    private const int MaximumDepth = 32;

    /// <summary>The fonts whose programs a PDF carries as a font file of one of these keys of its descriptor.</summary>
    private static readonly string[] FontFileKeys = [ "FontFile", "FontFile2", "FontFile3" ];

    /// <summary>Reads a PDF file.</summary>
    /// <exception cref="InvalidDataException">The bytes are not a PDF file, or it names no catalog with pages.</exception>
    public static PrintPdfInspection Read( ReadOnlySpan<byte> pdf )
    {
        var file = PdfFileSyntax.Read( pdf );
        var catalog = file.Catalog ?? throw new InvalidDataException( PrintModelText.ThePrintPdfCannotBeReadBack );
        List<( Dictionary<string, object?> Page, Inherited Inherited )> pages = [];
        CollectPages( file, file.Dictionary( PdfFileSyntax.Entry( catalog, "Pages" ) ), new( null, null, null ), pages, [], 0 );

        var pageRecords = pages.Select( ( page, index ) => new PrintPdfPage( index,
            Box( file, PdfFileSyntax.Entry( page.Page, "MediaBox" ) ?? page.Inherited.MediaBox ) ?? new(),
            Box( file, PdfFileSyntax.Entry( page.Page, "TrimBox" ) ),
            Box( file, PdfFileSyntax.Entry( page.Page, "BleedBox" ) ) )
        {
            Crop = Box( file, PdfFileSyntax.Entry( page.Page, "CropBox" ) ?? page.Inherited.CropBox )
        } )
            .ToImmutableArray();
        var images = pages.SelectMany( ( page, index ) => Placements( file, page.Page, page.Inherited, index ) ).ToImmutableArray();
        return new( pageRecords, ReadFonts( file ), images, ReadStructure( file, catalog ), ReadClaims( file, catalog ) );
    }

    /// <summary>The attributes a page takes from the page tree above it where it states none itself.</summary>
    private sealed record Inherited( object? MediaBox, object? CropBox, object? Resources );

    private static void CollectPages( PdfFileSyntax file,
        Dictionary<string, object?>? node,
        Inherited inherited,
        List<( Dictionary<string, object?>, Inherited )> pages,
        HashSet<Dictionary<string, object?>> seen,
        int depth )
    {
        if ( node is null || depth > MaximumDepth || !seen.Add( node ) )
            return;

        inherited = new( PdfFileSyntax.Entry( node, "MediaBox" ) ?? inherited.MediaBox,
            PdfFileSyntax.Entry( node, "CropBox" ) ?? inherited.CropBox,
            PdfFileSyntax.Entry( node, "Resources" ) ?? inherited.Resources );
        if ( file.Name( PdfFileSyntax.Entry( node, "Type" ) ) == "Page" )
        {
            pages.Add( ( node, inherited ) );
            return;
        }

        foreach ( var kid in file.Array( PdfFileSyntax.Entry( node, "Kids" ) ) )
        {
            CollectPages( file, file.Dictionary( kid ), inherited, pages, seen, depth + 1 );
        }
    }

    private static PrintPdfBox? Box( PdfFileSyntax file, object? value )
    {
        var corners = file.Array( value ).Select( file.Number ).ToList();
        return corners is [ { } left, { } bottom, { } right, { } top ] ? new PrintPdfBox( left, bottom, right, top ) : null;
    }

    private static ImmutableArray<PrintPdfFont> ReadFonts( PdfFileSyntax file )
    {
        var fonts = file.Objects.Values
            .Select( file.Dictionary )
            .OfType<Dictionary<string, object?>>()
            .Where( font => file.Name( PdfFileSyntax.Entry( font, "Type" ) ) == "Font" && file.Name( PdfFileSyntax.Entry( font, "Subtype" ) ) is not ( "CIDFontType0" or "CIDFontType2" ) );
        return
        [
            .. fonts
                .Select( font =>
                {
                    var type = file.Name( PdfFileSyntax.Entry( font, "Subtype" ) ) ?? "";
                    var name = file.Name( PdfFileSyntax.Entry( font, "BaseFont" ) ) ?? "";
                    var program = type == "Type0" ? file.Dictionary( file.Array( PdfFileSyntax.Entry( font, "DescendantFonts" ) ).FirstOrDefault() ) : font;
                    var descriptor = file.Dictionary( PdfFileSyntax.Entry( program, "FontDescriptor" ) );
                    var embedded = type == "Type3" || FontFileKeys.Any( key => file.Resolve( PdfFileSyntax.Entry( descriptor, key ) ) is PdfStream );
                    return new PrintPdfFont( name, type, embedded, SubsetTag().IsMatch( name ) );
                } )
                .Distinct()
                .OrderBy( font => font.Name, StringComparer.Ordinal )
        ];
    }

    /// <summary>Where the page's content, and the drawings it places, draw each image, with the size the current transformation gives it.</summary>
    private static IEnumerable<PrintPdfImage> Placements( PdfFileSyntax file, Dictionary<string, object?> page, Inherited inherited, int pageIndex )
    {
        var content = file.Array( PdfFileSyntax.Entry( page, "Contents" ) )
            .Select( file.Decoded )
            .OfType<byte[]>()
            .SelectMany( part => part.Append( ( byte ) '\n' ) )
            .ToArray();
        List<PrintPdfImage> images = [];
        Draw( file, content, file.Dictionary( PdfFileSyntax.Entry( page, "Resources" ) ?? inherited.Resources ), Matrix.Identity, new( pageIndex, images ), 0 );
        return images;
    }

    /// <summary>The page an image placement is collected for, and the collection.</summary>
    private sealed record Placing( int PageIndex, List<PrintPdfImage> Images );

    private static void Draw( PdfFileSyntax file, byte[] content, Dictionary<string, object?>? resources, Matrix start, Placing placing, int depth )
    {
        if ( depth > MaximumDepth )
            return;

        var current = start;
        Stack<Matrix> saved = [];
        List<object?> operands = [];
        foreach ( var token in PdfFileSyntax.Tokens( content ) )
        {
            if ( token is not PdfKeyword { Value: var operation } )
            {
                operands.Add( token );
                continue;
            }

            switch ( operation )
            {
                case "q":
                    saved.Push( current );
                    break;
                case "Q":
                    current = saved.Count > 0 ? saved.Pop() : start;
                    break;
                case "cm" when Matrix.From( operands ) is { } matrix:
                    current = matrix.Then( current );
                    break;
                case "Do" when operands is [ .., PdfName name ]:
                    Place( file, resources, name.Value, current, placing, depth );
                    break;
            }

            operands.Clear();
        }
    }

    private static void Place( PdfFileSyntax file, Dictionary<string, object?>? resources, string name, Matrix current, Placing placing, int depth )
    {
        var reference = PdfFileSyntax.Entry( file.Dictionary( PdfFileSyntax.Entry( resources, "XObject" ) ), name );
        if ( file.Resolve( reference ) is not PdfStream drawing )
            return;

        var dictionary = drawing.Dictionary;
        switch ( file.Name( PdfFileSyntax.Entry( dictionary, "Subtype" ) ) )
        {
            case "Image":
                var filters = file.Array( PdfFileSyntax.Entry( dictionary, "Filter" ) ).Select( file.Name ).OfType<string>().ToList();
                placing.Images.Add( new( placing.PageIndex,
                    reference is PdfReference { Number: var number } ? number : 0,
                    ( int ) ( file.Number( PdfFileSyntax.Entry( dictionary, "Width" ) ) ?? 0 ),
                    ( int ) ( file.Number( PdfFileSyntax.Entry( dictionary, "Height" ) ) ?? 0 ),
                    filters.Count == 0 ? "None" : string.Join( "+", filters.Select( filter => filter.Replace( "Decode", "", StringComparison.Ordinal ) ) ),
                    Math.Sqrt( current.A * current.A + current.B * current.B ),
                    Math.Sqrt( current.C * current.C + current.D * current.D ) ) );
                break;
            case "Form" when file.Decoded( drawing ) is { } content:
                var placed = ( Matrix.From( [ .. file.Array( PdfFileSyntax.Entry( dictionary, "Matrix" ) ).Select( file.Resolve ) ] ) ?? Matrix.Identity ).Then( current );
                Draw( file, content, file.Dictionary( PdfFileSyntax.Entry( dictionary, "Resources" ) ) ?? resources, placed, placing, depth + 1 );
                break;
        }
    }

    /// <summary>A transformation of PDF graphics, <c>[a b c d e f]</c>.</summary>
    private readonly record struct Matrix( double A, double B, double C, double D, double E, double F )
    {
        internal static Matrix Identity { get; } = new( 1, 0, 0, 1, 0, 0 );

        internal static Matrix? From( List<object?> operands ) =>
            operands is [ double a, double b, double c, double d, double e, double f ] ? new Matrix( a, b, c, d, e, f ) : null;

        /// <summary>This transformation followed by <paramref name="outer"/>, as <c>cm</c> composes with the current one.</summary>
        internal Matrix Then( Matrix outer ) => new( A * outer.A + B * outer.C,
            A * outer.B + B * outer.D,
            C * outer.A + D * outer.C,
            C * outer.B + D * outer.D,
            E * outer.A + F * outer.C + outer.E,
            E * outer.B + F * outer.D + outer.F );
    }

    private static PrintPdfStructure ReadStructure( PdfFileSyntax file, Dictionary<string, object?> catalog )
    {
        var root = file.Dictionary( PdfFileSyntax.Entry( catalog, "StructTreeRoot" ) );
        var counter = new StructureCounter( file );
        foreach ( var kid in file.Array( PdfFileSyntax.Entry( root, "K" ) ) )
        {
            counter.Visit( kid, 0 );
        }

        return new( root is not null,
            file.Resolve( PdfFileSyntax.Entry( file.Dictionary( PdfFileSyntax.Entry( catalog, "MarkInfo" ) ), "Marked" ) ) is true,
            counter.Elements.ToImmutableDictionary( StringComparer.Ordinal ),
            counter.FiguresWithoutAlternativeText,
            counter.TablesWithoutHeaders,
            counter.SkippedHeadingLevels,
            PdfFileSyntax.Text( file.Resolve( PdfFileSyntax.Entry( catalog, "Lang" ) ) ),
            file.Resolve( PdfFileSyntax.Entry( file.Dictionary( PdfFileSyntax.Entry( catalog, "ViewerPreferences" ) ), "DisplayDocTitle" ) ) is true );
    }

    /// <summary>The accumulation of one walk of a structure tree: elements by type and what an accessibility check counts.</summary>
    private sealed class StructureCounter( PdfFileSyntax file )
    {
        private readonly HashSet<Dictionary<string, object?>> _seen = [];
        private int _lastHeading;

        internal Dictionary<string, int> Elements { get; } = new( StringComparer.Ordinal );

        internal int FiguresWithoutAlternativeText { get; private set; }

        internal int TablesWithoutHeaders { get; private set; }

        internal int SkippedHeadingLevels { get; private set; }

        /// <summary>Counts an element and its descendants; returns whether a header cell is among them.</summary>
        internal bool Visit( object? value, int depth )
        {
            if ( depth > MaximumDepth * 8 || file.Dictionary( value ) is not { } element || !_seen.Add( element ) || file.Name( PdfFileSyntax.Entry( element, "S" ) ) is not { } type )
                return false;

            Elements[ type ] = Elements.GetValueOrDefault( type ) + 1;
            if ( type is [ 'H', >= '1' and <= '6' ] )
            {
                var level = type[ 1 ] - '0';
                if ( level > _lastHeading + 1 )
                {
                    SkippedHeadingLevels ++;
                }

                _lastHeading = level;
            }

            if ( type == "Figure" && PdfFileSyntax.Text( file.Resolve( PdfFileSyntax.Entry( element, "Alt" ) ) ).Length == 0
                                  && PdfFileSyntax.Text( file.Resolve( PdfFileSyntax.Entry( element, "ActualText" ) ) ).Length == 0 )
            {
                FiguresWithoutAlternativeText ++;
            }

            var header = file.Array( PdfFileSyntax.Entry( element, "K" ) )
                .Aggregate( type == "TH", ( found, kid ) => Visit( kid, depth + 1 ) || found );

            if ( type == "Table" && !header )
            {
                TablesWithoutHeaders ++;
            }

            return header;
        }
    }

    private static PrintPdfClaims ReadClaims( PdfFileSyntax file, Dictionary<string, object?> catalog )
    {
        var metadata = file.Decoded( PdfFileSyntax.Entry( catalog, "Metadata" ) );
        var xmp = metadata is null ? "" : Encoding.UTF8.GetString( metadata );
        var part = XmpValue( xmp, "pdfaid:part" );
        var level = XmpValue( xmp, "pdfaid:conformance" );
        var accessible = XmpValue( xmp, "pdfuaid:part" );
        return new( part is null ? null : part + level?.ToUpperInvariant(),
            int.TryParse( accessible, CultureInfo.InvariantCulture, out var uaPart ) ? uaPart : null,
            metadata is not null,
            file.Array( PdfFileSyntax.Entry( catalog, "OutputIntents" ) ).Count > 0 );
    }

    /// <summary>A simple property of XMP, written as an attribute or as an element.</summary>
    private static string? XmpValue( string xmp, string property )
    {
        var match = Regex.Match( xmp, Regex.Escape( property ) + """(?:\s*=\s*["'](?<value>[^"']*)["']|\s*>\s*(?<value>[^<\s]*)\s*<)""", RegexOptions.CultureInvariant );
        return match.Success ? match.Groups[ "value" ].Value : null;
    }

    /// <summary>The six capital letters and plus sign that name a font subset.</summary>
    [ GeneratedRegex( "^[A-Z]{6}\\+" ) ]
    private static partial Regex SubsetTag();
}
