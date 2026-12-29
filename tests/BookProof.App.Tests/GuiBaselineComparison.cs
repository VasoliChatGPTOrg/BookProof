using System.Text.Json;
using System.Text.Json.Nodes;
using SkiaSharp;

namespace Vipl.BookProof.App.Tests;

/// <summary>
/// Compares rendered captures with the approved baselines of this platform. Baselines change only through an explicit
/// approval; a mismatch writes the actual, expected and difference images instead of replacing anything.
/// </summary>
internal static class GuiBaselineComparison
{
    private const string ReportName = "comparison.json";

    /// <summary>A channel may drift by this much before a pixel counts as different; antialiasing varies below it.</summary>
    private const int ChannelTolerance = 24;

    /// <summary>The share of differing pixels a capture may have and still match its baseline.</summary>
    private const double DifferingPixelLimit = 0.001;

    // Scan 64-pixel squares at half-square intervals so changes can span cell boundaries.
    private const int RegionStride = 32;
    private const int RegionSize = 2 * RegionStride;
    private const int RegionDifferingPixelLimit = RegionSize * RegionSize / 20;

    private static readonly SKColor DifferenceMark = new( 255, 0, 255 );
    private static readonly JsonSerializerOptions Indented = new()
    {
        WriteIndented = true
    };

    internal sealed record Result( string Name, string Status, int DifferingPixels, double DifferingShare, string? Detail );

    internal static string Platform => OperatingSystem.IsWindows() ? "windows" : OperatingSystem.IsMacOS() ? "macos" : "linux";

    // #667. Copy only named, reviewed images from this manifest, without rendering a different frame.
    internal static int Approve( string captures, string baselines, string[] names )
    {
        var manifest = Path.Combine( captures, "manifest.json" );
        if ( names.Length == 0 || !File.Exists( manifest ) )
        {
            Console.Error.WriteLine( "Approval requires a capture manifest and explicit capture names." );
            return 1;
        }
        using var document = JsonDocument.Parse( File.ReadAllBytes( manifest ) );
        var available = document.RootElement.GetProperty( "captures" ).EnumerateArray()
            .Select( item => item.GetProperty( "name" ).GetString() ).ToHashSet( StringComparer.Ordinal );
        foreach ( var name in names )
        {
            if ( !string.IsNullOrWhiteSpace( name ) && name.IndexOfAny( [ '/', '\\', ':' ] ) < 0 && available.Contains( name )
                && File.Exists( Path.Combine( captures, name + ".png" ) ) )
                continue;

            Console.Error.WriteLine( $"Unknown capture: {name}" );
            return 1;
        }
        var target = Directory.CreateDirectory( Path.Combine( baselines, Platform ) );
        foreach ( var name in names )
        {
            File.Copy( Path.Combine( captures, name + ".png" ), Path.Combine( target.FullName, name + ".png" ), true );
            Console.WriteLine( $"Approved {name} as a {Platform} baseline" );
        }
        return 0;
    }

    /// <summary>Returns 0 when every approved baseline of this platform matches its capture.</summary>
    internal static int Run( string captures, string baselines, string output )
    {
        var approved = Path.Combine( baselines, Platform );
        Directory.CreateDirectory( output );
        var results = new List<Result>();
        if ( !Directory.Exists( approved ) || Directory.GetFiles( approved, "*.png" ).Length == 0 )
        {
            Console.WriteLine( "SKIPPED No approved baselines for " + Platform + "; nothing was compared." );
            Save( output, results, skipped: true );
            return 0;
        }

        foreach ( var expectedPath in Directory.GetFiles( approved, "*.png" ).Order( StringComparer.Ordinal ) )
        {
            var name = Path.GetFileNameWithoutExtension( expectedPath );
            var actualPath = Path.Combine( captures, name + ".png" );
            if ( !File.Exists( actualPath ) )
            {
                results.Add( new( name, "missing", 0, 0, "The capture run no longer renders this approved surface." ) );
                continue;
            }

            using var expected = SKBitmap.Decode( expectedPath );
            using var actual = SKBitmap.Decode( actualPath );
            var result = Compare( name, expected, actual, out var difference );
            results.Add( result );
            using ( difference )
            {
                if ( result.Status == "match" )
                    continue;
                File.Copy( actualPath, Path.Combine( output, name + ".actual.png" ), true );
                File.Copy( expectedPath, Path.Combine( output, name + ".expected.png" ), true );
                if ( difference is null )
                    continue;
                using var data = difference.Encode( SKEncodedImageFormat.Png, 100 );
                File.WriteAllBytes( Path.Combine( output, name + ".diff.png" ), data.ToArray() );
            }
        }

        Save( output, results, skipped: false );
        foreach ( var result in results )
        {
            Console.WriteLine( ( result.Status == "match" ? "MATCH " : "DIFFERENT " ) + result.Name + ( result.Detail is null ? "" : ": " + result.Detail ) );
        }
        var failures = results.Count( result => result.Status != "match" );
        Console.WriteLine( results.Count - failures + " captures match their baselines; " + failures + " differ." );
        return failures == 0 ? 0 : 1;
    }

    /// <summary>Compares two frames; the difference image marks every pixel beyond the channel tolerance.</summary>
    internal static Result Compare( string name, SKBitmap expected, SKBitmap actual, out SKBitmap? difference )
    {
        difference = null;
        if ( expected.Width != actual.Width || expected.Height != actual.Height )
        {
            return new( name, "size", 0, 1, $"Expected {expected.Width}x{expected.Height}, rendered {actual.Width}x{actual.Height}." );
        }

        // #670. Identical pixels in the same layout cannot contribute to either tolerance.
        if ( expected.Info.Equals( actual.Info ) && expected.RowBytes == actual.RowBytes &&
            expected.GetPixelSpan() is { IsEmpty: false } pixels && pixels.SequenceEqual( actual.GetPixelSpan() ) )
            return new( name, "match", 0, 0, null );

        var marked = new SKBitmap( expected.Width, expected.Height );
        var differing = 0;
        var ( left, top, right, bottom ) = ( expected.Width, expected.Height, 0, 0 );
        var cellColumns = ( expected.Width + RegionStride - 1 ) / RegionStride;
        var cellRows = ( expected.Height + RegionStride - 1 ) / RegionStride;
        // The extra row and column represent the empty pixels beyond the bottom and right edges.
        var cells = new int[ cellRows + 1, cellColumns + 1 ];
        for ( var y = 0; y < expected.Height; y ++ )
        {
            for ( var x = 0; x < expected.Width; x ++ )
            {
                var before = expected.GetPixel( x, y );
                var after = actual.GetPixel( x, y );
                var changed = Math.Abs( before.Red - after.Red ) > ChannelTolerance || Math.Abs( before.Green - after.Green ) > ChannelTolerance ||
                    Math.Abs( before.Blue - after.Blue ) > ChannelTolerance || Math.Abs( before.Alpha - after.Alpha ) > ChannelTolerance;
                if ( changed )
                {
                    differing ++;
                    ( left, top, right, bottom ) = ( Math.Min( left, x ), Math.Min( top, y ), Math.Max( right, x ), Math.Max( bottom, y ) );
                    cells[ y / RegionStride, x / RegionStride ] ++;
                }
                marked.SetPixel( x, y, changed ? DifferenceMark : Faded( before ) );
            }
        }

        var share = ( double ) differing / ( expected.Width * expected.Height );
        var region = LargestRegion( cells );
        if ( share <= DifferingPixelLimit && region.Count <= RegionDifferingPixelLimit )
        {
            marked.Dispose();
            return new( name, "match", differing, share, null );
        }
        difference = marked;
        var width = Math.Min( RegionSize, expected.Width - region.X );
        var height = Math.Min( RegionSize, expected.Height - region.Y );
        if ( share > DifferingPixelLimit )
        {
            // #675, run 2866: the log of a failure that a second run does not repeat has to tell where the pictures differ.
            return new( name,
                "pixels",
                differing,
                share,
                $"{differing} pixels ({share:P2}) differ beyond the tolerance of {ChannelTolerance} per channel. They lie between ({left}, {top}) and ({right}, {bottom}), " +
                $"{region.Count} of them in the {width}x{height} region at ({region.X}, {region.Y})." );
        }

        return new( name,
            "region",
            differing,
            share,
            $"{region.Count} pixels differ beyond the channel tolerance of {ChannelTolerance} in the {width}x{height} region at ({region.X}, {region.Y}). The region allows {RegionDifferingPixelLimit}." );
    }

    private static ( int X, int Y, int Count ) LargestRegion( int[ , ] cells )
    {
        ( int X, int Y, int Count ) largest = default;
        for ( var row = 0; row < cells.GetLength( 0 ) - 1; row ++ )
        {
            for ( var column = 0; column < cells.GetLength( 1 ) - 1; column ++ )
            {
                var count = cells[ row, column ] + cells[ row, column + 1 ] + cells[ row + 1, column ] + cells[ row + 1, column + 1 ];
                if ( count > largest.Count )
                {
                    largest = ( column * RegionStride, row * RegionStride, count );
                }
            }
        }

        return largest;
    }

    private static SKColor Faded( SKColor color )
    {
        var gray = ( byte ) ( 255 - ( 255 - ( color.Red + color.Green + color.Blue ) / 3 ) / 4 );
        return new( gray, gray, gray );
    }

    private static void Save( string output, IReadOnlyList<Result> results, bool skipped )
    {
        var report = new JsonObject
        {
            [ "platform" ] = Platform,
            [ "skipped" ] = skipped,
            [ "channelTolerance" ] = ChannelTolerance,
            [ "differingPixelLimit" ] = DifferingPixelLimit,
            [ "regionSize" ] = RegionSize,
            [ "regionDifferingPixelLimit" ] = RegionDifferingPixelLimit,
            [ "results" ] = new JsonArray( [ .. results.Select( JsonNode ( result ) => new JsonObject
            {
                [ "name" ] = result.Name,
                [ "status" ] = result.Status,
                [ "differingPixels" ] = result.DifferingPixels,
                [ "differingShare" ] = result.DifferingShare,
                [ "detail" ] = result.Detail
            } ) ] )
        };
        File.WriteAllText( Path.Combine( output, ReportName ), report.ToJsonString( Indented ) );
    }
}
