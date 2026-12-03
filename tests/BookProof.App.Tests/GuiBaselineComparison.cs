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
    internal const string ReportName = "comparison.json";

    /// <summary>A channel may drift by this much before a pixel counts as different; antialiasing varies below it.</summary>
    internal const int ChannelTolerance = 24;

    /// <summary>The share of differing pixels a capture may have and still match its baseline.</summary>
    internal const double DifferingPixelLimit = 0.001;

    private static readonly SKColor DifferenceMark = new( 255, 0, 255 );
    private static readonly JsonSerializerOptions Indented = new()
    {
        WriteIndented = true
    };

    internal sealed record Result( string Name, string Status, int DifferingPixels, double DifferingShare, string? Detail );

    internal static string Platform => OperatingSystem.IsWindows() ? "windows" : OperatingSystem.IsMacOS() ? "macos" : "linux";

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
                if ( difference is not null )
                {
                    using var data = difference.Encode( SKEncodedImageFormat.Png, 100 );
                    File.WriteAllBytes( Path.Combine( output, name + ".diff.png" ), data.ToArray() );
                }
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

        var marked = new SKBitmap( expected.Width, expected.Height );
        var differing = 0;
        for ( var y = 0; y < expected.Height; y ++ )
        {
            for ( var x = 0; x < expected.Width; x ++ )
            {
                var before = expected.GetPixel( x, y );
                var after = actual.GetPixel( x, y );
                var changed = Math.Abs( before.Red - after.Red ) > ChannelTolerance || Math.Abs( before.Green - after.Green ) > ChannelTolerance ||
                    Math.Abs( before.Blue - after.Blue ) > ChannelTolerance || Math.Abs( before.Alpha - after.Alpha ) > ChannelTolerance;
                differing += changed ? 1 : 0;
                marked.SetPixel( x, y, changed ? DifferenceMark : Faded( before ) );
            }
        }

        var share = ( double ) differing / ( expected.Width * expected.Height );
        if ( share <= DifferingPixelLimit )
        {
            marked.Dispose();
            return new( name, "match", differing, share, null );
        }
        difference = marked;
        return new( name, "pixels", differing, share, $"{differing} pixels ({share:P2}) differ beyond the tolerance of {ChannelTolerance} per channel." );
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
            [ "results" ] = new JsonArray( [ .. results.Select( result => ( JsonNode ) new JsonObject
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
