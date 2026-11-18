using System.Diagnostics;
using System.Reflection;
using System.Text.Json;
using SkiaSharp;

namespace BookProof.App.Startup;

/// <summary>Exercise the actual shipped binary without requiring a desktop or adjacent files.</summary>
internal static class DistributionVerification
{
    internal static void Run( string? reportPath )
    {
        using var runtime = StudioRuntime.Create();
        var applicationName = UiText.ApplicationName;
        var original = Book.LoadBytesAsync( "original.html", BundledAssets.Sample( "original.html" ) ).GetAwaiter().GetResult();
        var revision = Book.LoadBytesAsync( "revision.epub", BundledAssets.Sample( "revision.epub" ) ).GetAwaiter().GetResult();
        var comparison = ComparisonEngine.Compare( original, revision, new() );
        if ( comparison.Changes.Count == 0 )
        {
            throw new InvalidDataException( "Bundled books did not produce their expected editorial differences." );
        }

        var pdfBytes = BundledAssets.Sample( "source.pdf" );
        var pages = PDFtoImage.Conversion.GetPageCount( new MemoryStream( pdfBytes ) );
        using var pdf = new MemoryStream( pdfBytes );
        using var image = PDFtoImage.Conversion.ToImage( pdf, page: 0, options: new PDFtoImage.RenderOptions( Dpi: 40 ) );
        using var encoded = image.Encode( SKEncodedImageFormat.Png, 100 );
        using var typeface = SKTypeface.FromStream( new MemoryStream( BundledAssets.Font() ) );
        if ( pages < 1 || encoded.Size == 0 || typeface is null )
        {
            throw new InvalidDataException( "Native PDF/image/font verification failed." );
        }

        var licenses = BundledAssets.LicenseNames.Select( name => new
        {
            Name = name,
            Characters = BundledAssets.License( name ).Length
        } ).ToArray();
        if ( licenses.Any( license => license.Characters < 20 ) )
        {
            throw new InvalidDataException( "A bundled license is missing." );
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
            Licenses = licenses
        },
            new JsonSerializerOptions
            {
                WriteIndented = true
            } );
        if ( reportPath is not null )
        {
            File.WriteAllText( reportPath, report );
        }

        Console.WriteLine( report );
    }
}
