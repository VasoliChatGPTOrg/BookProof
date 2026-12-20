using System.Text.Json.Nodes;
using Avalonia.Automation;
using Avalonia.Layout;
using SkiaSharp;

namespace Vipl.BookProof.App.Tests;

internal sealed partial class GuiSuite
{
    private void LayoutReport()
    {
        Test( "The layout report flags a clipped command and an unnamed input but accepts scrolled and labeled content",
            () =>
        {
            var clippedCommand = new Button
            {
                Content = "Clipped command",
                Width = 160
            };
            var unnamedInput = new TextBox
            {
                Width = 60
            };
            var labeledInput = new TextBox
            {
                Width = 60
            };
            AutomationProperties.SetName( labeledInput, "Labeled input" );
            var scrolledCommand = new Button
            {
                Content = "Scrolled command",
                Margin = new Thickness( 0, 400, 0, 0 )
            };
            var fixture = Track( new Window
            {
                Width = 400,
                Height = 200,
                Content = new StackPanel
                {
                    Children =
                    {
                        new Border
                        {
                            Width = 80, ClipToBounds = true, HorizontalAlignment = HorizontalAlignment.Left, Child = clippedCommand
                        },
                        unnamedInput,
                        labeledInput,
                        new ScrollViewer
                        {
                            Height = 60, Content = scrolledCommand
                        }
                    }
                }
            } );
            fixture.Show();
            Dispatcher.UIThread.RunJobs();
            fixture.UpdateLayout();

            var controls = GuiCaptureReport.Describe( fixture );

            Check( Flag( Reported( "text", "Clipped command" ), "clipped" ), "A command cut off by a fixed border was not reported" );
            Check( controls.Count( control => Flag( control!, "unnamed" ) ) == 1, "Exactly the unlabeled input lacks an accessible name" );
            Check( !Flag( Reported( "automationName", "Labeled input" ), "unnamed" ), "A labeled input was reported as unnamed" );
            var scrolled = controls.SingleOrDefault( control => control![ "text" ]?.GetValue<string>() == "Scrolled command" );
            Check( scrolled is null || !Flag( scrolled, "clipped" ), "Content hidden by a scroll viewport was reported as clipped" );
            fixture.Close();
            return;

            JsonNode Reported( string key, string value ) => controls.Single( control => control![ key ]?.GetValue<string>() == value )!;

            bool Flag( JsonNode control, string flag ) => control[ flag ]!.GetValue<bool>();
        } );

        // #667. Exercise approval only in the isolated case directory. A bad name must reject the entire list.
        Test( "Baseline approval copies only explicitly reviewed frames from the manifest",
            () =>
        {
            var captures = Directory.CreateDirectory( Path.Combine( TempDirectory, "captures" ) ).FullName;
            var baselines = Path.Combine( TempDirectory, "baselines" );
            File.WriteAllText( Path.Combine( captures, "manifest.json" ), """{"captures":[{"name":"editor"},{"name":"ribbon"}]}""" );
            File.WriteAllBytes( Path.Combine( captures, "editor.png" ), [ 1, 2 ] );
            File.WriteAllBytes( Path.Combine( captures, "ribbon.png" ), [ 3, 4 ] );
            File.WriteAllBytes( Path.Combine( captures, "stale.png" ), [ 5, 6 ] );
            Check( GuiBaselineComparison.Approve( captures, baselines, [ "editor", "stale" ] ) != 0 && !Directory.Exists( baselines ),
                "A stale image allowed partial approval" );
            Check( GuiBaselineComparison.Approve( captures, baselines, [ "editor" ] ) == 0, "Approval failed for a reviewed frame" );
            var target = Path.Combine( baselines, GuiBaselineComparison.Platform );
            Check( File.ReadAllBytes( Path.Combine( target, "editor.png" ) ) is [ 1, 2 ] && Directory.GetFiles( target ).Length == 1,
                "Approval changed the selected image or copied another frame" );
        } );

        // #670 and #399 (be802d7a). Equal storage is conclusive only with the same pixel layout.
        // Exchanging the red and blue channels must still produce the original marked difference.
        Test( "Baseline comparison distinguishes different colors stored as identical bytes",
            () =>
        {
            using var red = new SKBitmap( 2, 1, SKColorType.Rgba8888, SKAlphaType.Opaque );
            using var copy = new SKBitmap( 2, 1, SKColorType.Rgba8888, SKAlphaType.Opaque );
            using var blue = new SKBitmap( 2, 1, SKColorType.Bgra8888, SKAlphaType.Opaque );
            red.Erase( SKColors.Red );
            copy.Erase( SKColors.Red );
            blue.Erase( SKColors.Blue );
            Check( red.GetPixelSpan().SequenceEqual( blue.GetPixelSpan() ), "The two channel layouts must have the same bytes" );

            var identical = GuiBaselineComparison.Compare( "copy", red, copy, out var none );
            Check( identical is { Status: "match", DifferingPixels: 0, DifferingShare: 0, Detail: null } && none is null );

            var changed = GuiBaselineComparison.Compare( "channels", red, blue, out var difference );
            using ( difference )
            {
                Check( changed is { Status: "pixels", DifferingPixels: 2, DifferingShare: 1 } );
                Check( difference?.GetPixel( 0, 0 ) == new SKColor( 255, 0, 255 ) );
            }
        } );

        // Issue #399 (be802d7a): tolerate minor rendering noise and report frame changes without rewriting a baseline.
        Test( "Baseline comparison accepts rendering noise, reports a changed region with a marked difference image and rejects a resized frame",
            () =>
        {
            using var expected = WhiteFrame( 100, 100 );
            using var noisy = WhiteFrame( 100, 100 );
            noisy.SetPixel( 5, 5, new( 240, 240, 240 ) );
            noisy.SetPixel( 6, 5, SKColors.Black );
            var accepted = GuiBaselineComparison.Compare( "noise", expected, noisy, out var none );
            Check( accepted is { Status: "match", DifferingPixels: 1 } && none is null, "Noise below both tolerances failed the comparison" );

            using var moved = WhiteFrame( 100, 100 );
            for ( var x = 20; x < 40; x ++ )
            {
                moved.SetPixel( x, 50, SKColors.Black );
            }
            var changed = GuiBaselineComparison.Compare( "moved", expected, moved, out var difference );
            using ( difference )
            {
                Check( changed is { Status: "pixels", DifferingPixels: 20 } && difference is not null, "A changed region matched its baseline" );
                Check( difference!.GetPixel( 25, 50 ) == new SKColor( 255, 0, 255 ) && difference.GetPixel( 60, 50 ) != new SKColor( 255, 0, 255 ),
                    "The difference image does not mark exactly the changed pixels" );
            }

            using var resized = WhiteFrame( 120, 100 );
            Check( GuiBaselineComparison.Compare( "resized", expected, resized, out _ ).Status == "size", "A resized frame matched its baseline" );
        } );

        // Issue #526 (TD-69): a visible ribbon change can fit within the full-window tolerance. The same
        // number of isolated pixels remains acceptable, and a change can cross both region boundaries.
        Test( "Baseline comparison finds localized changes even below the full-window pixel limit",
            () =>
        {
            using var expected = WhiteFrame( 512, 512 );
            using var isolated = WhiteFrame( 512, 512 );
            using var clustered = WhiteFrame( 512, 512 );
            for ( var y = 0; y < 15; y ++ )
            {
                for ( var x = 0; x < 15; x ++ )
                {
                    isolated.SetPixel( x * 32, y * 32, SKColors.Black );
                    clustered.SetPixel( 57 + x, 57 + y, SKColors.Black );
                }
            }

            var dispersed = GuiBaselineComparison.Compare( "isolated", expected, isolated, out var noDifference );
            Check( dispersed is { Status: "match", DifferingPixels: 225 } && noDifference is null,
                "Isolated pixels within the full-window limit failed the comparison" );

            var change = GuiBaselineComparison.Compare( "clustered", expected, clustered, out var difference );
            using ( difference )
            {
                Check( change.Status == "region" && change.DifferingPixels == dispersed.DifferingPixels && change.DifferingShare == dispersed.DifferingShare
                    && change.Detail?.Contains( "225 pixels", StringComparison.Ordinal ) == true && difference is not null,
                    "A localized change crossing region boundaries matched its baseline" );
            }
        } );

        Test( "Every ribbon tab, the comparison workspace and the style editor expose no clipped or unnamed controls",
            () =>
        {
            var studio = OpenDemoDesign();
            studio.SelectParagraph( studio.Session.Open( BookSide.Revision, "book.xhtml" ), 1 );
            var initial = Snapshot( studio.Session.Project.After! );

            foreach ( var ( size, width ) in CaptureWidths )
            {
                foreach ( var kind in ShowEachRibbonTab( studio, width ) )
                {
                    Clean( studio, kind + " at the " + size + " width" );
                }
            }

            ResizeStudio( studio, 1440 );
            Execute( studio, "two-way" );
            Clean( studio, "Two-way comparison" );
            Execute( studio, "three-way" );
            Clean( studio, "Three-way comparison" );
            var editor = TrackView( new StyleEditorDialog( BookStyles.Defaults[ 0 ] ) );
            editor.Show( studio );
            Clean( editor, "Style editor" );
            editor.Close();
            Check( Preserved( studio.Session.Project.After!, initial ) );
            return;

            void Clean( TopLevel surface, string name )
            {
                Dispatcher.UIThread.RunJobs();
                surface.UpdateLayout();
                var findings = GuiCaptureReport.Faults( surface );
                Check( findings.Length == 0, name + " has clipped or unnamed controls: " + string.Join( "; ", findings ) );
            }
        } );
    }

    private static SKBitmap WhiteFrame( int width, int height )
    {
        var frame = new SKBitmap( width, height );
        frame.Erase( SKColors.White );
        return frame;
    }
}
