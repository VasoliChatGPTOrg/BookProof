using System.Buffers.Binary;
using PeachDrawing.PDF;
using Vipl.BookProof.Core.Localization;
using Vipl.BookProof.Print;

namespace Vipl.BookProof.Tests;

// Issue #592 (follow-up to #447): installed-font selection, license-aware PDF embedding, the font-size mapping of the font
// shorthand and of the legacy font element, generic remapping with portable fonts, mixed scripts with fallback, the
// searchable text layer of the PDF and profile reset. The portable fonts are SIL OFL test assets of the PeachPDF submodule,
// embedded in this test assembly, so no check depends on what a system has installed.
internal sealed partial class CoreSuite
{
    private const string PrintTestFontPath = "OEBPS/fonts/probni.ttf";

    /// <summary>A mixed Latin and Cyrillic paragraph with emphasis, the text whose layer and fonts the checks read.</summary>
    private const string PrintMixedScripts = "<p>Štampa <em>kurzivom</em> i Друго поглавље.</p>";

    private async Task PrintFontRightsChecks()
    {
        var sourceSans = PrintTestFont( "SourceSans3-Regular.ttf" );

        // Issue #592 ("honor OS/2 fsType embedding rights"; "report unsupported rather than falsely claim"): the rights are read
        // from the OS/2 table of TrueType, WOFF and WOFF2 data; several usage bits are read by the least restrictive; a
        // font without readable rights is unknown, never granted.
        await Test( "Embedding rights are read from the OS/2 fsType of TrueType, WOFF and WOFF2 fonts, and only installable, preview and editable fonts that permit subsets and outlines may be embedded",
            () =>
            {
                ( ushort FsType, bool Embedding, bool Subsetting, bool Outlines, bool Pdf )[] cases =
                [
                    ( 0x0000, true, true, true, true ),
                    ( 0x0002, false, true, true, false ),
                    ( 0x0004, true, true, true, true ),
                    ( 0x0006, true, true, true, true ),
                    ( 0x0008, true, true, true, true ),
                    ( 0x0102, false, false, true, false ),
                    ( 0x0108, true, false, true, false ),
                    ( 0x0200, true, true, false, false )
                ];
                foreach ( var ( fsType, embedding, subsetting, outlines, pdf ) in cases )
                {
                    var read = FontEmbeddingRights.Read( WithFsType( sourceSans, fsType ) );
                    Check( read is { } rights && rights.FsType == fsType && rights.PermitsEmbedding == embedding && rights.PermitsSubsetting == subsetting && rights.PermitsOutlines == outlines
                           && rights.PermitsPdfSubsetEmbedding == pdf,
                        $"The rights of fsType 0x{fsType:X4} were not read as stated: {read}" );
                }

                Check( FontEmbeddingRights.Read( sourceSans ) is { FsType: 0 } && FontEmbeddingRights.Read( PrintTestFont( "LiberationMono-Regular.woff" ) ) is { FsType: 0 }
                       && FontEmbeddingRights.Read( PrintTestFont( "Inter-Medium.woff2" ) ) is { PermitsPdfSubsetEmbedding: true },
                    $"The rights of a TrueType, WOFF or WOFF2 font were not read: {FontEmbeddingRights.Read( sourceSans )} {FontEmbeddingRights.Read( PrintTestFont( "LiberationMono-Regular.woff" ) )} {FontEmbeddingRights.Read( PrintTestFont( "Inter-Medium.woff2" ) )}" );
                Check( FontEmbeddingRights.Read( WithoutOs2( sourceSans ) ) is null && FontEmbeddingRights.Read( sourceSans.AsSpan( 0, 40 ) ) is null
                       && FontEmbeddingRights.Read( "not a font"u8 ) is null && !FontEmbeddingRights.IsFontData( "<svg/>"u8 ) && FontEmbeddingRights.IsFontData( sourceSans ),
                    "A font without readable rights, a truncated font or other data was given rights" );
                Check( new FontEmbeddingRights( 0x0102 ).ToString() == "0x0102", "The field is not shown as it is stated" );
                return Task.CompletedTask;
            } );

        // Issue #592 ("installed font enumeration/selector"; #447 "missing font warning", "license-aware behavior"): a font
        // field accepts any family name besides its listed choices, and states before printing that a stated family is not
        // installed or that its license forbids the PDF's embedding; generic families are always available.
        await Test( "A font field accepts an installed family besides its choices, and the inspector reports a stated family that is not installed or whose license forbids embedding",
            () =>
            {
                var catalog = new PrintFontCatalog( [ "Zeta Serif", " ", "Alfa Sans", "alfa sans", "Zabranjen" ],
                    family => family == "Zabranjen" ? new FontEmbeddingRights( FontEmbeddingRights.RestrictedLicense ) : new FontEmbeddingRights( 0 ) );
                Check( catalog.Families.SequenceEqual( [ "Alfa Sans", "Zabranjen", "Zeta Serif" ] ) && catalog.IsAvailable( " ALFA SANS " ) && catalog.IsAvailable( "monospace" ) && !catalog.IsAvailable( "Nema 592" )
                       && catalog.Rights( "serif" ) is null && catalog.Rights( "zabranjen" ) is { PermitsEmbedding: false } && PrintFontCatalog.Empty.Families.IsEmpty,
                    "The catalog does not list each installed family once in order with its rights" );

                var font = PrintSettingRegistry.Find( "font" )!;
                Check( font is { Kind: PrintSettingKind.Choice, OpenChoices: true } && font.Accepts( PrintSettingValue.Of( "Alfa Sans" ) ) && font.Accepts( PrintSettingValue.Of( "Georgia" ) )
                       && !font.Accepts( PrintSettingValue.Of( "  " ) ) && !font.Accepts( PrintSettingValue.Of( "Dva\nreda" ) ) && !font.Accepts( PrintSettingValue.Of( new string( 'a', 300 ) ) )
                       && !PrintSettingRegistry.Find( "fallback" )!.Accepts( PrintSettingValue.Of( "Alfa Sans" ) ) && !PrintSettingRegistry.Find( "orientation" )!.Accepts( PrintSettingValue.Of( "Alfa Sans" ) )
                       && new[] { "serif", "sans", "mono" }.All( key => PrintSettingRegistry.Find( key ) is { OpenChoices: true } ),
                    "A font field does not accept an installed family, or another choice accepts any name" );

                var profile = PrintProfileStating( ( "font", "Nema 592" ), ( "serif", "Zabranjen" ), ( "mono", "Alfa Sans" ), ( "embedFamily", "Nema 592" ) );
                Check( Problems( "font" ).SequenceEqual( [ ErrorText.Format( ErrorText.PrintFontFamilyNotAvailable, "Nema 592" ) ] )
                       && Problems( "embedFamily" ).SequenceEqual( [ ErrorText.Format( ErrorText.PrintFontFamilyNotAvailable, "Nema 592" ) ] )
                       && Problems( "serif" ).SequenceEqual( [ ErrorText.Format( ErrorText.PrintFontLicenseForbidsEmbedding, "Zabranjen", "0x0002" ) ] ) && Problems( "mono" ).IsEmpty
                       && PrintSettingStatuses.Of( profile, font, PrintAuthorStyle.None ).Problems.IsEmpty,
                    "The inspector does not report the stated family that is not installed or may not be embedded" );
                Check( PrintFontCatalog.RightsMessage( "F", new( 0x0108 ) ) == ErrorText.Format( ErrorText.PrintFontLicenseForbidsSubsetting, "F", "0x0108" )
                       && PrintFontCatalog.RightsMessage( "F", new( 0x0200 ) ) == ErrorText.Format( ErrorText.PrintFontLicensePermitsBitmapsOnly, "F", "0x0200" ),
                    "A license that forbids subsets or outlines is not named as such" );
                return Task.CompletedTask;

                ImmutableArray<string> Problems( string key ) => PrintSettingStatuses.Of( profile, PrintSettingRegistry.Find( key )!, PrintAuthorStyle.None, catalog ).Problems;
            } );

        // Issue #592 ("verify generic remapping with portable test fonts, mixed scripts/fallback, searchable PDF text layer and
        // Unicode, profile reset"): the profile's serif family can be a family the book brings; text the book's font has no
        // glyphs for falls back to another face; the PDF's text layer holds the Unicode text; a reset returns the engine's serif.
        await Test( "A generic family maps to a font the book brings, characters outside its range fall back, the PDF text layer holds the mixed-script text and a reset restores the engine's family",
            async () =>
            {
                var book = await PrintFontBook( "@font-face { font-family: 'Probni Latin 592'; src: url(fonts/probni.ttf); unicode-range: U+0000-024F } body { font-family: serif }",
                    PrintMixedScripts + "<p>" + PrintLatinParagraph + "</p>",
                    WithFsType( sourceSans, FontEmbeddingRights.Editable ) );
                var before = ResourceBytes( book );

                var mapped = await PrintOnA6( book, PrintProfileStating( ( "serif", "Probni Latin 592" ) ) );
                var engine = await PrintOnA6( book, PrintProfileStating() );
                var reset = await PrintOnA6( book, PrintFontStyle.SettingKeys.Aggregate( PrintProfileStating( ( "serif", "Probni Latin 592" ) ), PrintProfiles.Reset ) );
                Check( UsesTestFont( mapped ) && mapped.Layout.Fonts.Any( font => font.Rights is { FsType: FontEmbeddingRights.Editable } ) && mapped.Layout.Fonts.Count( font => !IsTestFont( font ) ) >= 1,
                    "The mapped family did not set the Latin text with the cyrillic falling back to another face: " + Faces( mapped ) );
                Check( !UsesTestFont( engine ) && !UsesTestFont( reset ) && reset.Pdf.SequenceEqual( engine.Pdf ),
                    "Without the mapping, or after a reset, the book's font replaced the engine's serif: " + Faces( engine ) + " / " + Faces( reset ) );

                foreach ( var output in new[] { mapped, engine } )
                {
                    var text = PdfText( output );
                    Check( text.Contains( "Štampa", StringComparison.Ordinal ) && text.Contains( "kurzivom", StringComparison.Ordinal ) && text.Contains( "Друго поглавље", StringComparison.Ordinal ),
                        "The PDF's text layer does not hold the mixed-script text: " + text );
                }

                Check( SameResources( book, before ) && book.Documents.All( document => !document.Dirty ), "Printing with a mapped family changed the book" );
                Check( Encoding.Latin1.GetString( [ .. mapped.Pdf ] ).Contains( "/FontFile", StringComparison.Ordinal ) && mapped.Layout.Findings.All( finding => finding.Kind == PrintFindingKind.MissingGlyph ),
                    "The fonts of the print were not embedded, or the mapping reported something: " + string.Join( " | ", mapped.Layout.Findings.Select( finding => finding.Message ) ) );
            } );

        // Issue #592 ("honor OS/2 fsType embedding rights, subset/embed policies (report unsupported rather than falsely
        // claim)"): a font file of the book whose license forbids embedding, subsetting or outlines is not served to the
        // engine, so the PDF does not embed it, and the print says why; one that permits it is used; unreadable rights are
        // reported, never claimed.
        await Test( "A book font whose license forbids embedding, subsetting or outlines is left out of the PDF with a finding, a permitted one is embedded, and unreadable rights are reported",
            async () =>
            {
                const string css = "@font-face { font-family: 'Probni 592'; src: url(fonts/probni.ttf) } body { font-family: 'Probni 592', serif }";
                ( ushort FsType, string? Reason )[] cases =
                [
                    ( FontEmbeddingRights.RestrictedLicense, ErrorText.PrintFontLicenseForbidsEmbedding ),
                    ( FontEmbeddingRights.NoSubsetting, ErrorText.PrintFontLicenseForbidsSubsetting ),
                    ( FontEmbeddingRights.BitmapOnly, ErrorText.PrintFontLicensePermitsBitmapsOnly ),
                    ( FontEmbeddingRights.PreviewAndPrint | FontEmbeddingRights.RestrictedLicense, null ),
                    ( FontEmbeddingRights.Editable, null )
                ];
                foreach ( var ( fsType, reason ) in cases )
                {
                    var book = await PrintFontBook( css, PrintMixedScripts, WithFsType( sourceSans, fsType ) );
                    var output = await PrintOnA6( book, PrintProfileStating() );
                    var licensed = output.Layout.Findings.Where( finding => finding.Kind is PrintFindingKind.FontLicenseForbidsEmbedding or PrintFindingKind.FontEmbeddingRightsUnknown ).ToArray();
                    var text = PdfText( output );
                    if ( reason is null )
                    {
                        Check( UsesTestFont( output ) && licensed.Length == 0, $"A font that permits embedding (fsType 0x{fsType:X4}) was not used, or reported: " + Faces( output ) );
                        continue;
                    }

                    var expected = ErrorText.Format( ErrorText.PrintBookFontNotEmbedded, ErrorText.Format( reason, PrintTestFontPath, $"0x{fsType:X4}" ) );
                    Check( !UsesTestFont( output ) && licensed.Select( finding => ( finding.Kind, finding.Message ) ).SequenceEqual( [ ( PrintFindingKind.FontLicenseForbidsEmbedding, expected ) ] )
                           && text.Contains( "Друго поглавље", StringComparison.Ordinal ) && !output.Layout.Findings.Any( finding => finding.Kind == PrintFindingKind.UnavailableResource ),
                        $"A font whose license forbids the PDF's embedding (fsType 0x{fsType:X4}) was embedded or not reported: " + Faces( output ) + " / "
                        + string.Join( " | ", output.Layout.Findings.Select( finding => finding.Message ) ) );
                }

                var unknown = await PrintOnA6( await PrintFontBook( css, PrintMixedScripts, WithoutOs2( sourceSans ) ), PrintProfileStating() );
                Check( unknown.Layout.Findings.Any( finding => finding.Kind == PrintFindingKind.FontEmbeddingRightsUnknown
                                                               && finding.Message == ErrorText.Format( ErrorText.PrintBookFontRightsUnknown, PrintTestFontPath ) ),
                    "A book font without readable rights was not reported: " + string.Join( " | ", unknown.Layout.Findings.Select( finding => finding.Message ) ) );
            } );

        // Issue #592 ("font-size mapping including unsupported shorthand/legacy cases"; #447 "relative sizes"): the size in a
        // font shorthand is rescaled like a font-size declaration, and a relative size, a system font or a shorthand without
        // a size stays as written.
        await Test( "The size in a font shorthand follows the profile's base size, with the style, weight, line height and family kept, and a relative or missing size stays",
            () =>
            {
                var scale = new PrintFontScale( 10, PrintFontScale.ParseScale( "8, 9, 10, 11, 14, 18, 24, 32" )!.Value );
                CheckRescaled( scale.RescaleShorthand,
                    "shorthand",
                    [
                        ( "12pt serif", "1.2rem serif" ),
                        ( " bold 15pt/2 serif", " bold 1.5rem/2 serif" ),
                        ( "italic small-caps 700 condensed 20px \"Times New Roman\", serif", "italic small-caps 700 condensed 1.5rem \"Times New Roman\", serif" ),
                        ( "LARGE/1.2 Georgia", "1.2727rem/1.2 Georgia" ),
                        ( "1.5em serif", null ),
                        ( "700 120% serif", null ),
                        ( "smaller serif", null ),
                        ( "-4pt serif", null ),
                        ( "caption", null ),
                        ( "bold serif", null ),
                        ( "calc( 10pt + 1em ) serif", null ),
                        ( "", null )
                ] );

                var floor = PrintStylePolicy.KeepEverything.WithFontScale( scale ).WithLineHeightFloor( new( 1.2m ) );
                Check( floor.Stylesheet( "p { font: 12pt/1 serif }" ) is { Rescaled: 1, NotRaised: 1, Text: "p { font: 1.2rem/1 serif }" },
                    "A rescaled shorthand with a line height was not reported as not raised" );
                return Task.CompletedTask;
            } );

        // Issue #592 ("font-size mapping including ... legacy cases"): the engine does not read the size attribute of HTML's
        // legacy font element, so the print gives each size the keyword the HTML Standard maps it to, rescaled where the
        // profile rescales the book; a rule of the book for the element still wins.
        await Test( "The legacy font element prints at the keyword size of its size attribute, follows a stated base size and yields to the book's own rule",
            async () =>
            {
                const string body = "<p>a1<br/>a2</p><p><font size='5'>e1<br/>e2</font></p><p class='k'>k1<br/>k2</p><p><font size='+3'>f1<br/>f2</font></p>"
                                    + "<p class='x'>x1<br/>x2</p><p class='short'>s1<br/>s2</p>";
                var book = await PrintBodyBook( "body { font-size: 10pt } p.short { font: bold 15pt/2 serif } p.k { font-size: x-large } p.x { font-size: xx-large } font { display: block }", "", body );
                var own = ( await PrintLinesOnA6( book, ( "leading", 2 ), [] ) ).Layout;
                Check( Near( Size( own, "e" ), Size( own, "k" ) ) && Near( Size( own, "f" ), Size( own, "x" ) ) && Size( own, "e" ) > Size( own, "a" ) + 1 && Near( Size( own, "s" ), 15 ),
                    $"The legacy sizes did not print as their keywords: {Size( own, "e" )} {Size( own, "k" )} {Size( own, "f" )} {Size( own, "x" )}" );

                var scaled = ( await PrintLinesOnA6( book, ( "leading", 2 ), [ ( "size", 12 ) ] ) ).Layout;
                Check( Near( Size( scaled, "a" ), 12 ) && Near( Size( scaled, "e" ), 12 * 18 / 11.0 ) && Near( Size( scaled, "f" ), 12 * 24 / 11.0 ) && Near( Size( scaled, "s" ), 18 ),
                    $"The legacy and shorthand sizes did not follow the base size: {Size( scaled, "e" )} {Size( scaled, "f" )} {Size( scaled, "s" )}" );

                var ruled = await PrintBodyBook( "body { font-size: 10pt } p.k { font-size: x-large } p.x { font-size: xx-large } font { font-size: 7pt; display: block }", "", body );
                Check( Near( Size( ( await PrintLinesOnA6( ruled, ( "leading", 2 ), [] ) ).Layout, "e" ), 7 ), "The book's rule for the font element did not win over its size attribute" );
                Check( PrintFontStyle.Read( PrintProfileStating(), PrintAuthorStyle.None ).LegacySizeCss.StartsWith( ":where(font[size=\"1\"], font[size=\"-2\"], font[size=\"-3\"]", StringComparison.Ordinal ),
                    "The smallest legacy size does not gather every value that clamps to it" );
                return;

                static bool Near( double measured, double expected ) => Math.Abs( measured - expected ) < PrintMeasureTolerance;

                static double Size( PrintLayout layout, string name ) => PrintFontSizeOf( layout, name );
            } );
        return;

        static bool IsTestFont( PrintFontUse font ) => font.Face.Contains( "Source Sans", StringComparison.OrdinalIgnoreCase ) || font.Family.Contains( "Probni", StringComparison.Ordinal );

        static bool UsesTestFont( PrintOutput output ) => output.Layout.Fonts.Any( IsTestFont );

        // The text layer of the first page with each run of white space as one space, as a search of the PDF reads it.
        static string PdfText( PrintOutput output ) => string.Join( ' ', PdfPageSource.Open( [ .. output.Pdf ] ).GetText( 0 ).Text.Split( ( char[]? ) null, StringSplitOptions.RemoveEmptyEntries ) );

        static string Faces( PrintOutput output ) => string.Join( ", ", output.Layout.Fonts.Select( font => $"{font.Family}/{font.Face}/{font.Rights}" ) );
    }

    /// <summary>The bytes of a portable test font embedded in this assembly.</summary>
    private static byte[] PrintTestFont( string name )
    {
        using var stream = typeof( CoreSuite ).Assembly.GetManifestResourceStream( "BookProof.Tests.Fonts." + name ) ?? throw new InvalidOperationException( name );
        using var copy = new MemoryStream();
        stream.CopyTo( copy );
        return copy.ToArray();
    }

    /// <summary>A copy of a TrueType font whose OS/2 table states another fsType; the table checksum is not corrected, which no reader here checks.</summary>
    private static byte[] WithFsType( byte[] font, ushort fsType )
    {
        var copy = font.ToArray();
        BinaryPrimitives.WriteUInt16BigEndian( copy.AsSpan( Os2Offset( copy ) + 8 ), fsType );
        return copy;
    }

    /// <summary>A copy of a TrueType font whose OS/2 table is renamed, so that it states no rights.</summary>
    private static byte[] WithoutOs2( byte[] font )
    {
        var copy = font.ToArray();
        var tables = BinaryPrimitives.ReadUInt16BigEndian( copy.AsSpan( 4 ) );
        for ( var index = 0; index < tables; index ++ )
        {
            var record = copy.AsSpan( 12 + index * 16 );
            if ( record[ .. 4 ].SequenceEqual( "OS/2"u8 ) )
            {
                "OS/3"u8.CopyTo( record );
            }
        }

        return copy;
    }

    private static int Os2Offset( byte[] font )
    {
        var tables = BinaryPrimitives.ReadUInt16BigEndian( font.AsSpan( 4 ) );
        for ( var index = 0; index < tables; index ++ )
        {
            var record = font.AsSpan( 12 + index * 16 );
            if ( record[ .. 4 ].SequenceEqual( "OS/2"u8 ) )
                return ( int ) BinaryPrimitives.ReadUInt32BigEndian( record[ 8 .. ] );
        }

        throw new InvalidOperationException( "The font has no OS/2 table" );
    }

    /// <summary>A one-chapter Serbian book whose stylesheet and body are given, carrying a font file at <see cref="PrintTestFontPath"/>.</summary>
    private static async Task<Book> PrintFontBook( string stylesheet, string body, byte[] font )
    {
        const string package = "<package xmlns='http://www.idpf.org/2007/opf' version='3.0' unique-identifier='id'><metadata xmlns:dc='http://purl.org/dc/elements/1.1/'>"
                               + "<dc:identifier id='id'>fontovi</dc:identifier><dc:title>Fontovi</dc:title><dc:language>sr-Latn</dc:language></metadata><manifest>"
                               + "<item id='glava' href='glava.xhtml' media-type='application/xhtml+xml'/><item id='css' href='knjiga.css' media-type='text/css'/>"
                               + "<item id='font' href='fonts/probni.ttf' media-type='font/ttf'/></manifest><spine><itemref idref='glava'/></spine></package>";
        var chapter = "<?xml version='1.0' encoding='utf-8'?><html xmlns='http://www.w3.org/1999/xhtml'><head><title>Fontovi</title>"
                      + $"<link rel='stylesheet' href='knjiga.css'/></head><body>{body}</body></html>";
        return await Book.LoadBytesAsync( "fontovi.epub",
            await EpubBytes( "OEBPS/content.opf",
                new Dictionary<string, byte[]>
                {
                    [ "OEBPS/content.opf" ] = Encoding.UTF8.GetBytes( package ),
                    [ PrintStyleSheet ] = Encoding.UTF8.GetBytes( stylesheet ),
                    [ PrintStyleChapter ] = Encoding.UTF8.GetBytes( chapter ),
                    [ PrintTestFontPath ] = font
                } ) );
    }
}
