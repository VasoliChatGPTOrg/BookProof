using System.Text.Json.Nodes;
using Avalonia.Automation;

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
                            Width = 80, ClipToBounds = true, HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left, Child = clippedCommand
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
            JsonNode Reported( string key, string value ) => controls.Single( control => control![ key ]?.GetValue<string>() == value )!;
            bool Flag( JsonNode control, string flag ) => control[ flag ]!.GetValue<bool>();

            Check( Flag( Reported( "text", "Clipped command" ), "clipped" ), "A command cut off by a fixed border was not reported" );
            Check( controls.Count( control => Flag( control!, "unnamed" ) ) == 1, "Exactly the unlabeled input lacks an accessible name" );
            Check( !Flag( Reported( "automationName", "Labeled input" ), "unnamed" ), "A labeled input was reported as unnamed" );
            var scrolled = controls.SingleOrDefault( control => control![ "text" ]?.GetValue<string>() == "Scrolled command" );
            Check( scrolled is null || !Flag( scrolled, "clipped" ), "Content hidden by a scroll viewport was reported as clipped" );
            fixture.Close();
        } );

        // Issue #399 (be802d7a): tolerate minor rendering noise and report frame changes without rewriting a baseline.
        Test( "Baseline comparison accepts rendering noise, reports a changed region with a marked difference image and rejects a resized frame",
            () =>
        {
            using var expected = WhiteFrame( 100, 100 );
            using var noisy = WhiteFrame( 100, 100 );
            noisy.SetPixel( 5, 5, new( 240, 240, 240 ) );
            noisy.SetPixel( 6, 5, SkiaSharp.SKColors.Black );
            var accepted = GuiBaselineComparison.Compare( "noise", expected, noisy, out var none );
            Check( accepted.Status == "match" && accepted.DifferingPixels == 1 && none is null, "Noise below both tolerances failed the comparison" );

            using var moved = WhiteFrame( 100, 100 );
            for ( var x = 20; x < 40; x ++ )
            {
                moved.SetPixel( x, 50, SkiaSharp.SKColors.Black );
            }
            var changed = GuiBaselineComparison.Compare( "moved", expected, moved, out var difference );
            using ( difference )
            {
                Check( changed.Status == "pixels" && changed.DifferingPixels == 20 && difference is not null, "A changed region matched its baseline" );
                Check( difference!.GetPixel( 25, 50 ) == new SkiaSharp.SKColor( 255, 0, 255 ) && difference.GetPixel( 60, 50 ) != new SkiaSharp.SKColor( 255, 0, 255 ),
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
                    isolated.SetPixel( x * 32, y * 32, SkiaSharp.SKColors.Black );
                    clustered.SetPixel( 57 + x, 57 + y, SkiaSharp.SKColors.Black );
                }
            }

            var dispersed = GuiBaselineComparison.Compare( "isolated", expected, isolated, out var noDifference );
            Check( dispersed.Status == "match" && dispersed.DifferingPixels == 225 && noDifference is null,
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

            void Clean( TopLevel surface, string name )
            {
                Dispatcher.UIThread.RunJobs();
                surface.UpdateLayout();
                var findings = GuiCaptureReport.Describe( surface )
                    .Where( control => control![ "clipped" ]!.GetValue<bool>() || control[ "unnamed" ]!.GetValue<bool>() )
                    .Select( control => control![ "type" ] + " " + ( control[ "name" ] ?? control[ "automationName" ] ?? control[ "text" ] ) + " " + control[ "bounds" ]!.ToJsonString() )
                    .ToArray();
                Check( findings.Length == 0, name + " has clipped or unnamed controls: " + string.Join( "; ", findings ) );
            }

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
            var editor = Track( new StyleEditorDialog( BookStyles.Defaults[ 0 ] ) );
            editor.Show( studio );
            Clean( editor, "Style editor" );
            editor.Close();
            Check( Preserved( studio.Session.Project.After!, initial ) );
            studio.CloseTestSession();
        } );
    }

    private static SkiaSharp.SKBitmap WhiteFrame( int width, int height )
    {
        var frame = new SkiaSharp.SKBitmap( width, height );
        frame.Erase( SkiaSharp.SKColors.White );
        return frame;
    }
}
