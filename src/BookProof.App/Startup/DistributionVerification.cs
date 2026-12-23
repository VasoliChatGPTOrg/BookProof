using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using System.Resources;
using System.Text.Json;
using System.Text.Json.Serialization;
using HarfBuzzSharp;
using PDFtoImage;
using SkiaSharp;
using Svg.Skia;
using Vipl.BookProof.BookModel.Localization;
using Vipl.BookProof.Modules;
using Vipl.BookProof.Preferences;
using Buffer = HarfBuzzSharp.Buffer;
using RenderOptions = PDFtoImage.RenderOptions;

namespace Vipl.BookProof.App.Startup;

/// <summary>Exercise the actual shipped binary without requiring a desktop or adjacent files.</summary>
internal static partial class DistributionVerification
{
    internal const string Flag = "--verify-distribution";
    private const int ProbeDpi = 40;
    private const int SvgProbeSize = 8;
    private const int LosslessPngQuality = 100;
    private const int MinimumLicenseCharacters = 20;

    internal static async Task RunAsync( string? reportPath )
    {
        await Console.Error.WriteLineAsync( nameof( StudioRuntime.Create ) );
        using var runtime = StudioRuntime.Create();
        var applicationName = UiText.ApplicationName;
        var original = await Book.LoadBytesAsync( "original.html", BundledAssets.Sample( "original.html" ) );
        var revision = await Book.LoadBytesAsync( "revision.epub", BundledAssets.Sample( "revision.epub" ) );
        var comparison = ComparisonEngine.Compare( original, revision, new() );
        if ( comparison.Changes.Count == 0 )
        {
            throw new InvalidDataException( UiText.BundledBooksDidNotProduceTheirExpectedEditorialDifferences );
        }

        var pdfBytes = BundledAssets.Sample( "source.pdf" );
        using var countStream = new MemoryStream( pdfBytes );
        await Console.Error.WriteLineAsync( nameof( Conversion.GetPageCount ) );
        var pages = Conversion.GetPageCount( countStream );
        using var pdf = new MemoryStream( pdfBytes );
        await Console.Error.WriteLineAsync( nameof( Conversion.ToImage ) );
        using var image = Conversion.ToImage( pdf, page: 0, options: new RenderOptions( Dpi: ProbeDpi ) );
        await Console.Error.WriteLineAsync( nameof( SKBitmap.Encode ) );
        using var encoded = image.Encode( SKEncodedImageFormat.Png, LosslessPngQuality );
        await Console.Error.WriteLineAsync( nameof( SKTypeface.FromStream ) );
        var fontBytes = BundledAssets.Font();
        using var typeface = SKTypeface.FromStream( new MemoryStream( fontBytes ) );
        if ( pages < 1 || encoded.Size == 0 || typeface is null )
        {
            throw new InvalidDataException( UiText.NativePDFImageFontVerificationFailed );
        }

        await Console.Error.WriteLineAsync( "HarfBuzzSharp.Font.Shape" );
        var shapedGlyphs = VerifyShaping( fontBytes );
        await Console.Error.WriteLineAsync( "Svg.Skia.SKSvg.Load" );
        VerifySvgRaster();

        var licenses = BundledAssets.LicenseNames.Select( name => new BundledLicense( name, BundledAssets.License( name ).Length ) ).ToArray();
        if ( licenses.Any( license => license.Characters < MinimumLicenseCharacters ) )
        {
            throw new InvalidDataException( UiText.ABundledLicenseIsMissing );
        }

        var serbian = CultureInfo.GetCultureInfo( InterfaceLanguageSetting.SerbianLatinTag );
        if ( UiText.Resources.GetString( nameof( UiText.TheSerbianInterfaceCatalogIsMissing ), serbian ) == UiText.Resources.GetString( nameof( UiText.TheSerbianInterfaceCatalogIsMissing ), CultureInfo.InvariantCulture )
            || ShellText.Resources.GetString( nameof( ShellText.Saved ), serbian ) == ShellText.Resources.GetString( nameof( ShellText.Saved ), CultureInfo.InvariantCulture )
            || BookModelErrors.Resources.GetString( nameof( BookModelErrors.AnXMLTagIsIncomplete ), serbian ) == BookModelErrors.Resources.GetString( nameof( BookModelErrors.AnXMLTagIsIncomplete ), CultureInfo.InvariantCulture ) )
        {
            throw new InvalidDataException( UiText.TheSerbianInterfaceCatalogIsMissing );
        }

        VerifyInterfaceLanguages();

        var assembly = typeof( App ).Assembly;
        var process = Environment.ProcessPath!;
        var file = FileVersionInfo.GetVersionInfo( process );
        var report = JsonSerializer.Serialize( new DistributionReport( assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion,
            file.FileVersion,
            process,
            CrashReporting.ApplicationDirectory,
            applicationName,
            runtime.Options.Pdf.PreviewDpi,
            comparison.Changes.Count,
            pages,
            image.Width,
            image.Height,
            typeface.FamilyName,
            [ .. InterfaceLanguageSetting.Available.Select( locale => locale.InterfaceCulture.Name ) ],
            licenses,
            shapedGlyphs ),
            ReportJson.Default.DistributionReport );
        if ( reportPath is not null )
        {
            await File.WriteAllTextAsync( reportPath, report );
        }

        Console.WriteLine( report );
    }

    // #521: a package carries the text of every language it offers for each catalog of the edition, not only for the shell.
    private static void VerifyInterfaceLanguages()
    {
        ResourceManager[] catalogs = [ UiText.Resources, ControlsText.Resources, BookModelErrors.Resources, .. FullStudioModules.Modules.OfType<ILocalizedModule>().Select( module => module.Texts ) ];
        foreach ( var locale in InterfaceLanguageSetting.Available.Where( locale => locale != InterfaceLocales.English ) )
        {
            var missing = catalogs.FirstOrDefault( catalog => !InterfaceLanguageFiles.Holds( locale.Catalog, catalog.BaseName[ ( catalog.BaseName.LastIndexOf( '.' ) + 1 ) .. ] )
                && catalog.GetResourceSet( CultureInfo.GetCultureInfo( locale.Catalog ), createIfNotExists: true, tryParents: false ) is null );
            if ( missing is not null )
            {
                throw new InvalidDataException( UiText.Format( UiText.AnInterfaceCatalogIsMissing, missing.BaseName, locale.Name ) );
            }
        }
    }

    // Issue #516: use the same bundled font through the native HarfBuzz library in the shipped package.
    private static int VerifyShaping( byte[] fontBytes )
    {
        using var stream = new MemoryStream( fontBytes );
        using var blob = Blob.FromStream( stream );
        using var face = new Face( blob, 0 );
        using var font = new Font( face );
        using var buffer = new Buffer();
        var sample = "BookProof"u8;
        buffer.AddUtf8( sample );
        buffer.GuessSegmentProperties();
        font.SetFunctionsOpenType();
        font.Shape( buffer );
        var glyphs = buffer.GetGlyphInfoSpan();
        if ( glyphs.Length != sample.Length || buffer.GetGlyphPositionSpan()[ 0 ].XAdvance <= 0 )
        {
            throw new InvalidDataException( UiText.NativeTextShapingVerificationFailed );
        }
        foreach ( var glyph in glyphs )
        {
            if ( glyph.Codepoint == 0 )
            {
                throw new InvalidDataException( UiText.NativeTextShapingVerificationFailed );
            }
        }

        return glyphs.Length;
    }

    // Issue #516: check pixels from the packaged SVG renderer without a window or platform font.
    private static void VerifySvgRaster()
    {
        using var source = new MemoryStream( [ .. """
            <svg xmlns="http://www.w3.org/2000/svg" width="8" height="8">
              <rect x="2" y="2" width="4" height="4" fill="#ff0000"/>
            </svg>
            """u8 ] );
        using var svg = new SKSvg();
        var picture = svg.Load( source );
        if ( picture is null )
        {
            throw new InvalidDataException( UiText.NativeSvgVerificationFailed );
        }

        using var pixels = new SKBitmap( SvgProbeSize, SvgProbeSize );
        using var canvas = new SKCanvas( pixels );
        canvas.Clear( SKColors.Transparent );
        canvas.DrawPicture( picture );
        if ( pixels.GetPixel( SvgProbeSize / 2, SvgProbeSize / 2 ) != SKColors.Red || pixels.GetPixel( 0, 0 ).Alpha != 0 )
        {
            throw new InvalidDataException( UiText.NativeSvgVerificationFailed );
        }
    }

    private sealed record BundledLicense( string Name, int Characters );

    /// <summary>The verification report; its members keep the names and order the release checks read.</summary>
    private sealed record DistributionReport( string? Version,
        string? FileVersion,
        string Executable,
        string ApplicationDirectory,
        string ApplicationName,
        int ConfiguredPdfDpi,
        int Changes,
        int PdfPages,
        int ImageWidth,
        int ImageHeight,
        string Font,
        string[] InterfaceLanguages,
        BundledLicense[] Licenses,
        int ShapedGlyphs );

    [ JsonSourceGenerationOptions( WriteIndented = true ) ]
    [ JsonSerializable( typeof( DistributionReport ) ) ]
    private sealed partial class ReportJson : JsonSerializerContext;
}
