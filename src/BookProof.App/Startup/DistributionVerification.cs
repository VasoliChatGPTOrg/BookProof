using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using System.Text.Json;
using Vipl.BookProof.Core.Localization;
using SkiaSharp;

namespace Vipl.BookProof.App.Startup;

/// <summary>Exercise the actual shipped binary without requiring a desktop or adjacent files.</summary>
internal static class DistributionVerification
{
    internal const string Flag = "--verify-distribution";
    private const int ProbeDpi = 40;
    private const int LosslessPngQuality = 100;
    private const int MinimumLicenseCharacters = 20;

    private static readonly JsonSerializerOptions ReportOptions = new()
    {
        WriteIndented = true
    };

    internal static async Task RunAsync( string? reportPath )
    {
        Console.Error.WriteLine( nameof( StudioRuntime.Create ) );
        using var runtime = StudioRuntime.Create();
        var applicationName = UiText.ApplicationName;
        var original = await Book.LoadBytesAsync( "original.html", BundledAssets.Sample( "original.html" ) ).ConfigureAwait(false);
        var revision = await Book.LoadBytesAsync( "revision.epub", BundledAssets.Sample( "revision.epub" ) ).ConfigureAwait(false);
        var comparison = ComparisonEngine.Compare( original, revision, new() );
        if ( comparison.Changes.Count == 0 )
        {
            throw new InvalidDataException( UiText.BundledBooksDidNotProduceTheirExpectedEditorialDifferences );
        }

        var pdfBytes = BundledAssets.Sample( "source.pdf" );
        using var countStream = new MemoryStream( pdfBytes );
        Console.Error.WriteLine( nameof( PDFtoImage.Conversion.GetPageCount ) );
        var pages = PDFtoImage.Conversion.GetPageCount( countStream );
        using var pdf = new MemoryStream( pdfBytes );
        Console.Error.WriteLine( nameof( PDFtoImage.Conversion.ToImage ) );
        using var image = PDFtoImage.Conversion.ToImage( pdf, page: 0, options: new PDFtoImage.RenderOptions( Dpi: ProbeDpi ) );
        Console.Error.WriteLine( nameof( SKBitmap.Encode ) );
        using var encoded = image.Encode( SKEncodedImageFormat.Png, LosslessPngQuality );
        Console.Error.WriteLine( nameof( SKTypeface.FromStream ) );
        using var typeface = SKTypeface.FromStream( new MemoryStream( BundledAssets.Font() ) );
        if ( pages < 1 || encoded.Size == 0 || typeface is null )
        {
            throw new InvalidDataException( UiText.NativePDFImageFontVerificationFailed );
        }

        var licenses = BundledAssets.LicenseNames.Select( name => new
        {
            Name = name,
            Characters = BundledAssets.License( name ).Length
        } ).ToArray();
        if ( licenses.Any( license => license.Characters < MinimumLicenseCharacters ) )
        {
            throw new InvalidDataException( UiText.ABundledLicenseIsMissing );
        }

        var serbian = CultureInfo.GetCultureInfo( InterfaceLanguageSetting.SerbianLatinTag );
        if ( UiText.Resources.GetString( nameof( UiText.Saved ), serbian ) == UiText.Resources.GetString( nameof( UiText.Saved ), CultureInfo.InvariantCulture )
            || ErrorText.Resources.GetString( nameof( ErrorText.AnXMLTagIsIncomplete ), serbian ) == ErrorText.Resources.GetString( nameof( ErrorText.AnXMLTagIsIncomplete ), CultureInfo.InvariantCulture ) )
        {
            throw new InvalidDataException( UiText.TheSerbianInterfaceCatalogIsMissing );
        }

        var assembly = typeof( App ).Assembly;
        var process = Environment.ProcessPath!;
        var file = FileVersionInfo.GetVersionInfo( process );
        var report = JsonSerializer.Serialize( new
        {
            Version = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion,
            FileVersion = file.FileVersion,
            Executable = process,
            ApplicationDirectory = CrashReporting.ApplicationDirectory,
            ApplicationName = applicationName,
            ConfiguredPdfDpi = runtime.Options.Pdf.PreviewDpi,
            Changes = comparison.Changes.Count,
            PdfPages = pages,
            ImageWidth = image.Width,
            ImageHeight = image.Height,
            Font = typeface.FamilyName,
            InterfaceLanguages = new[] { InterfaceLanguageSetting.EnglishTag, serbian.Name },
            Licenses = licenses
        },
            ReportOptions );
        if ( reportPath is not null )
        {
            await File.WriteAllTextAsync( reportPath, report ).ConfigureAwait(false);
        }

        Console.WriteLine( report );
    }
}
