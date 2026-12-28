using System.Text.Json.Nodes;
using Avalonia.Automation;
using Avalonia.Layout;
using SkiaSharp;
using Vipl.BookProof.Ribbon.Rendering;
using IconPath = Avalonia.Controls.Shapes.Path;

namespace Vipl.BookProof.App.Tests;

public sealed partial class ShellChecks
{
    // #709. Compare the V18 inventory by routed command even if a caption changes or two buttons share a label.
    [ AvaloniaFact( DisplayName = "Capture trees distinguish live ribbon commands from unrelated tags" ) ]
    public void ReportRibbonPlacements()
    {
        var studio = OpenDemoDesign();
        ResizeStudio( studio, 1680 );
        SelectRibbonPage( studio, StudioRibbonTab.Format );
        var button = studio.Commands[ "bold" ].OfType<Button>().First( item => item.IsEffectivelyVisible && item.GetVisualAncestors().Contains( studio.Ribbon ) );
        var group = button.GetVisualAncestors().OfType<RibbonGroup>().First();
        var name = AutomationProperties.GetName( button );
        studio.Ribbon.Tag = button.Tag;
        var controls = GuiCaptureReport.Describe( studio );
        var command = Assert.Single( controls, item => item?[ "commandId" ]?.GetValue<string>() == "bold" && item[ "ribbonGroup" ] is not null );
        Assert.Equal( group.Label, command![ "ribbonGroup" ]!.GetValue<string>() );
        Assert.Equal( name, command[ "automationName" ]?.GetValue<string>() );
        var header = Assert.Single( controls, item => item?[ "name" ]?.GetValue<string>() == "StudioRibbon" );
        Assert.Null( header![ "commandId" ] );
        studio.CloseTestSession();
    }

    [ AvaloniaFact( DisplayName = "The layout report flags a clipped command and an unnamed input but accepts scrolled and labeled content" ) ]
    public void LayoutReportFlagsClippedCommand()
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

        Assert.True( Flag( Reported( "text", "Clipped command" ), "clipped" ), "A command cut off by a fixed border was not reported" );
        Assert.True( controls.Count( control => Flag( control!, "unnamed" ) ) == 1, "Exactly the unlabeled input lacks an accessible name" );
        Assert.False( Flag( Reported( "automationName", "Labeled input" ), "unnamed" ), "A labeled input was reported as unnamed" );
        var scrolled = controls.SingleOrDefault( control => control![ "text" ]?.GetValue<string>() == "Scrolled command" );
        Assert.True( scrolled is null || !Flag( scrolled, "clipped" ), "Content hidden by a scroll viewport was reported as clipped" );
        fixture.Close();
        return;

        JsonNode Reported( string key, string value ) => controls.Single( control => control![ key ]?.GetValue<string>() == value )!;

        bool Flag( JsonNode control, string flag ) => control[ flag ]!.GetValue<bool>();
    }

    // Issue #399, acceptance "Automated ... layout ... tests demonstrate failures on representative defects and pass after correction"
    // and section 4 (unintended clipping, overlap and empty icon cells; deliberate layers are no fault): a small toolbar is broken in
    // one way at a time. The report must name exactly the broken control, and list nothing for the correct toolbar.
    [ AvaloniaTheory( DisplayName = "The layout report names a clipped label, an overlap and a missing icon in a toolbar and accepts the corrected toolbar" ) ]
    [ InlineData( "none", null ) ]
    [ InlineData( "clipped label", "clipped by Slot" ) ]
    [ InlineData( "overlap", "overlaps Button Save" ) ]
    [ InlineData( "text overlap", "overlaps Button Save" ) ]
    [ InlineData( "missing icon", "shows no icon or text" ) ]
    [ InlineData( "empty command", "shows no icon or text" ) ]
    [ InlineData( "layers", null ) ]
    public void LayoutReportNamesRepresentativeDefects( string defect, string? expected )
    {
        var save = Command( "Save", StudioControls.Glyph( "save" ) );
        var second = Command( "Undo", defect == "empty command" ? null : StudioControls.Glyph( "undo" ) );
        if ( defect == "missing icon" )
        {
            ( ( IconPath ) ( ( Viewbox ) second.Content! ).Child! ).Data = null;
        }

        var note = StudioControls.Text( "Saved" );
        var slot = new Border
        {
            Name = "Slot",
            ClipToBounds = true,
            Width = defect == "clipped label" ? 40 : 160,
            HorizontalAlignment = HorizontalAlignment.Left,
            Child = new Button
            {
                Content = "Export the book",
                Width = 150
            }
        };
        var toolbar = defect == "layers" ? new Panel() : new Grid
        {
            ColumnDefinitions = new( "40,40,200,*" )
        };
        toolbar.Children.AddRange( [ save, second, slot, note ] );
        Grid.SetColumn( second, defect == "overlap" ? 0 : 1 );
        Grid.SetColumn( slot, 2 );
        Grid.SetColumn( note, defect == "text overlap" ? 0 : 3 );
        var window = Track( new Window
        {
            Width = 500,
            Height = 100,
            Content = toolbar
        } );
        window.Show();
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();

        var faults = GuiCaptureReport.Faults( window );

        Assert.True( expected is null ? faults.Length == 0 : faults.Any( fault => fault.EndsWith( expected, StringComparison.Ordinal ) ),
            defect + " was reported as: " + string.Join( "; ", faults ) );
        Assert.True( faults.Length == ( expected is null ? 0 : defect.EndsWith( "overlap", StringComparison.Ordinal ) ? 2 : 1 ),
            defect + " must name only the controls it breaks: " + string.Join( "; ", faults ) );
        window.Close();
        return;

        Button Command( string name, Control? icon )
        {
            var button = new Button
            {
                Content = icon,
                Width = 36,
                Height = 32
            };
            StudioControls.Describe( button, name );
            return button;
        }
    }

    // #667. Exercise approval only in the isolated case directory. A bad name must reject the entire list.
    [ AvaloniaFact( DisplayName = "Baseline approval copies only explicitly reviewed frames from the manifest" ) ]
    public void BaselineApprovalCopiesOnlyReviewedFrames()
    {
        var captures = Directory.CreateDirectory( Path.Combine( TempDirectory, "captures" ) ).FullName;
        var baselines = Path.Combine( TempDirectory, "baselines" );
        File.WriteAllText( Path.Combine( captures, "manifest.json" ), """{"captures":[{"name":"editor"},{"name":"ribbon"}]}""" );
        File.WriteAllBytes( Path.Combine( captures, "editor.png" ), [ 1, 2 ] );
        File.WriteAllBytes( Path.Combine( captures, "ribbon.png" ), [ 3, 4 ] );
        File.WriteAllBytes( Path.Combine( captures, "stale.png" ), [ 5, 6 ] );
        Assert.True( GuiBaselineComparison.Approve( captures, baselines, [ "editor", "stale" ] ) != 0 && !Directory.Exists( baselines ),
            "A stale image allowed partial approval" );
        Assert.True( GuiBaselineComparison.Approve( captures, baselines, [ "editor" ] ) == 0, "Approval failed for a reviewed frame" );
        var target = Path.Combine( baselines, GuiBaselineComparison.Platform );
        Assert.True( File.ReadAllBytes( Path.Combine( target, "editor.png" ) ) is [ 1, 2 ] && Directory.GetFiles( target ).Length == 1,
            "Approval changed the selected image or copied another frame" );
    }

    // #670 and #399 (be802d7a). Equal storage is conclusive only with the same pixel layout.
    // Exchanging the red and blue channels must still produce the original marked difference.
    [ AvaloniaFact( DisplayName = "Baseline comparison distinguishes different colors stored as identical bytes" ) ]
    public void BaselineComparisonDistinguishesStoredColors()
    {
        using var red = new SKBitmap( 2, 1, SKColorType.Rgba8888, SKAlphaType.Opaque );
        using var copy = new SKBitmap( 2, 1, SKColorType.Rgba8888, SKAlphaType.Opaque );
        using var blue = new SKBitmap( 2, 1, SKColorType.Bgra8888, SKAlphaType.Opaque );
        red.Erase( SKColors.Red );
        copy.Erase( SKColors.Red );
        blue.Erase( SKColors.Blue );
        Assert.True( red.GetPixelSpan().SequenceEqual( blue.GetPixelSpan() ), "The two channel layouts must have the same bytes" );

        var identical = GuiBaselineComparison.Compare( "copy", red, copy, out var none );
        Assert.True( identical is { Status: "match", DifferingPixels: 0, DifferingShare: 0, Detail: null } && none is null );

        var changed = GuiBaselineComparison.Compare( "channels", red, blue, out var difference );
        using ( difference )
        {
            Assert.True( changed is { Status: "pixels", DifferingPixels: 2, DifferingShare: 1 } );
            Assert.True( difference?.GetPixel( 0, 0 ) == new SKColor( 255, 0, 255 ) );
        }
    }

    // Issue #399 (be802d7a): tolerate minor rendering noise and report frame changes without rewriting a baseline.
    [ AvaloniaFact( DisplayName = "Baseline comparison accepts rendering noise, reports a changed region with a marked difference image and rejects a resized frame" ) ]
    public void BaselineComparisonAcceptsRenderingNoise()
    {
        using var expected = WhiteFrame( 100, 100 );
        using var noisy = WhiteFrame( 100, 100 );
        noisy.SetPixel( 5, 5, new( 240, 240, 240 ) );
        noisy.SetPixel( 6, 5, SKColors.Black );
        var accepted = GuiBaselineComparison.Compare( "noise", expected, noisy, out var none );
        Assert.True( accepted is { Status: "match", DifferingPixels: 1 } && none is null, "Noise below both tolerances failed the comparison" );

        using var moved = WhiteFrame( 100, 100 );
        for ( var x = 20; x < 40; x ++ )
        {
            moved.SetPixel( x, 50, SKColors.Black );
        }
        var changed = GuiBaselineComparison.Compare( "moved", expected, moved, out var difference );
        using ( difference )
        {
            Assert.True( changed is { Status: "pixels", DifferingPixels: 20 } && difference is not null, "A changed region matched its baseline" );
            Assert.True( difference.GetPixel( 25, 50 ) == new SKColor( 255, 0, 255 ) && difference.GetPixel( 60, 50 ) != new SKColor( 255, 0, 255 ),
                "The difference image does not mark exactly the changed pixels" );
        }

        using var resized = WhiteFrame( 120, 100 );
        Assert.True( GuiBaselineComparison.Compare( "resized", expected, resized, out _ ).Status == "size", "A resized frame matched its baseline" );
    }

    // Issue #526 (TD-69): a visible ribbon change can fit within the full-window tolerance. The same
    // number of isolated pixels remains acceptable, and a change can cross both region boundaries.
    [ AvaloniaFact( DisplayName = "Baseline comparison finds localized changes even below the full-window pixel limit" ) ]
    public void BaselineComparisonFindsLocalizedChanges()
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
        Assert.True( dispersed is { Status: "match", DifferingPixels: 225 } && noDifference is null,
            "Isolated pixels within the full-window limit failed the comparison" );

        var change = GuiBaselineComparison.Compare( "clustered", expected, clustered, out var difference );
        using ( difference )
        {
            Assert.True( change.Status == "region" && change.DifferingPixels == dispersed.DifferingPixels && change.DifferingShare == dispersed.DifferingShare
                && change.Detail?.Contains( "225 pixels", StringComparison.Ordinal ) == true && difference is not null,
                "A localized change crossing region boundaries matched its baseline" );
        }
    }

    [ AvaloniaFact( DisplayName = "Every ribbon tab, the comparison workspace and the style editor expose no clipped or unnamed controls" ) ]
    public void NoControlIsClippedOrUnnamed()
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
        Assert.True( Preserved( studio.Session.Project.After!, initial ) );
        return;

        static void Clean( TopLevel surface, string name )
        {
            Dispatcher.UIThread.RunJobs();
            surface.UpdateLayout();
            var findings = GuiCaptureReport.Faults( surface );
            Assert.True( findings.Length == 0, name + " has clipped, unnamed, overlapping or empty controls: " + string.Join( "; ", findings ) );
        }
    }

    private static SKBitmap WhiteFrame( int width, int height )
    {
        var frame = new SKBitmap( width, height );
        frame.Erase( SKColors.White );
        return frame;
    }
}
