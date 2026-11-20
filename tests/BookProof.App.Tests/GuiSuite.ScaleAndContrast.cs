using System.Runtime.InteropServices;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Styling;

internal sealed partial class GuiSuite
{
    private const double IconGrid = 24;
    private const double IconStroke = 1.75;
    private const double IconCellPadding = 4;
    private const int IconSheetColumns = 16;
    private const int BytesPerPixel = 4;

    // The strongest pixel of an icon moves at least this share of the way from the background to the ink, even for
    // a round dot at 16 px and 100 %, where the 1.75-unit stroke is 1.17 px wide.
    private const double MinimumPeakStrokeCoverage = 0.25;

    // Summed ink coverage, in whole pixels, for each rendered pixel of the icon's edge.
    private const double MinimumInkPerEdgePixel = 0.125;

    private static readonly double[] IconSizes = [ 16, 20, 24 ];
    private static readonly double[] RenderScales = [ 1, 1.5, 2 ];

    private static PlatformColorValues HighContrastPlatform( PlatformThemeVariant brightness ) => new()
    {
        ThemeVariant = brightness,
        ContrastPreference = ColorContrastPreference.High
    };

    private void ScaleAndContrastChecks()
    {
        Test( "OS high contrast selects high-contrast Studio tokens for System, Light and Dark, keeps 7:1 text and leaves book bytes unchanged",
            () =>
        {
            var dark = HighContrastPlatform( PlatformThemeVariant.Dark );
            var light = HighContrastPlatform( PlatformThemeVariant.Light );
            var standard = new PlatformColorValues
            {
                ThemeVariant = PlatformThemeVariant.Dark
            };
            Check( StudioThemes.Variant( AppearancePreference.System, dark ) == StudioThemes.HighContrastDark && StudioThemes.Variant( AppearancePreference.System, light ) == StudioThemes.HighContrastLight );
            Check( StudioThemes.Variant( AppearancePreference.Light, dark ) == StudioThemes.HighContrastLight && StudioThemes.Variant( AppearancePreference.Dark, light ) == StudioThemes.HighContrastDark );
            Check( StudioThemes.Variant( AppearancePreference.System, standard ) == ThemeVariant.Default && StudioThemes.Variant( AppearancePreference.Dark, standard ) == ThemeVariant.Dark );

            var studio = OpenStudio();
            Pump( studio.LoadBookAsync( BookSide.Original, Sample( "original.html" ) ) );
            Pump( studio.LoadBookAsync( BookSide.Revision, Sample( "revision.epub" ) ) );
            var revision = studio.Session.Project.After!;
            var bytes = Snapshot( revision );
            foreach ( var platform in new[] { dark, light } )
            {
                StudioAppearance.Show( AppearancePreference.System, platform );
                Dispatcher.UIThread.RunJobs();
                var variant = StudioThemes.Variant( AppearancePreference.System, platform );
                Check( StudioAppearance.Current == AppearancePreference.System && studio.ActualThemeVariant == variant && studio.AppearanceStatus.Text == UiText.HighContrast,
                    $"{variant.Key} was not shown for System" );
                foreach ( var mode in new[] { "mode-edit", "mode-compare" } )
                {
                    Execute( studio, mode );
                    studio.UpdateLayout();
                    var failures = ContrastFailures( studio, EnhancedContrast ).Distinct().ToArray();
                    Check( failures.Length == 0, $"{variant.Key} {mode}: {failures.Length} elements below enhanced contrast: " + string.Join( "; ", failures.Take( ReportedContrastFailures ) ) );
                }
            }

            Check( Preserved( revision, bytes ), "Switching to high contrast changed the book" );

            // A running workspace follows later OS changes into and out of high contrast for every preference.
            var os = new ScriptedPlatformColors( standard );
            StudioAppearance.FollowPlatform( os );
            foreach ( var ( preference, changed, expected ) in new[]
            {
                ( AppearancePreference.Dark, light, StudioThemes.HighContrastDark ),
                ( AppearancePreference.Dark, standard, ThemeVariant.Dark ),
                ( AppearancePreference.System, light, StudioThemes.HighContrastLight ),
                ( AppearancePreference.System, standard, ThemeVariant.Default )
            } )
            {
                StudioAppearance.Show( preference, os.GetColorValues() );
                os.Change( changed );
                Dispatcher.UIThread.RunJobs();
                Check( Application.Current!.RequestedThemeVariant == expected && StudioAppearance.Current == preference,
                    $"{preference} did not follow the OS to {expected.Key}" );
                Check( studio.AppearanceStatus.Text == ( StudioThemes.IsHighContrast( studio.ActualThemeVariant ) ? UiText.HighContrast : StudioThemes.IsDark( studio.ActualThemeVariant ) ? UiText.Dark : UiText.Light ) );
            }
            StudioAppearance.Show( AppearancePreference.Light );
            Check( studio.ActualThemeVariant == ThemeVariant.Light && studio.AppearanceStatus.Text == UiText.Light );
            studio.CloseTestSession();
        } );

        Test( "Every icon stays inside its grid and draws visible strokes at 16, 20 and 24 pixels and 100, 150 and 200 percent in standard and high-contrast themes",
            () =>
        {
            using var manifest = System.Text.Json.JsonDocument.Parse( File.ReadAllText( Path.Combine( root, "src/BookProof.App/Assets/Icons/icons.json" ) ) );
            var ids = manifest.RootElement.GetProperty( "icons" ).EnumerateArray().Select( icon => icon.GetProperty( "id" ).GetString()! ).ToArray();
            var pen = new Pen( Brushes.Black, IconStroke, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round );
            var grid = new Rect( 0, 0, IconGrid, IconGrid );
            var outside = ids.Where( id => !grid.Contains( StudioControls.IconGeometry( id ).GetRenderBounds( pen ) ) ).ToArray();
            Check( outside.Length == 0, "Icons whose strokes leave the 24-unit grid and clip: " + string.Join( ", ", outside ) );

            var rowsPerSize = ( ids.Length + IconSheetColumns - 1 ) / IconSheetColumns;
            var sheet = new Grid
            {
                RowDefinitions = new( string.Join( ",", Enumerable.Repeat( "Auto", IconSizes.Length * rowsPerSize ) ) ),
                ColumnDefinitions = new( string.Join( ",", Enumerable.Repeat( "Auto", IconSheetColumns ) ) )
            };
            var cells = new List<( string Id, double Size, Viewbox Glyph )>();
            for ( var row = 0; row < IconSizes.Length; row ++ )
            {
                for ( var index = 0; index < ids.Length; index ++ )
                {
                    var id = ids[ index ];
                    var glyph = StudioControls.Glyph( id );
                    glyph.Width = glyph.Height = IconSizes[ row ];
                    var cell = new Border
                    {
                        Padding = new( IconCellPadding ),
                        Child = glyph
                    };
                    Grid.SetRow( cell, row * rowsPerSize + index / IconSheetColumns );
                    Grid.SetColumn( cell, index % IconSheetColumns );
                    sheet.Children.Add( cell );
                    cells.Add( ( id, IconSizes[ row ], glyph ) );
                }
            }

            var window = Track( new Window
            {
                Classes = { "studio" },
                SizeToContent = SizeToContent.WidthAndHeight,
                Content = sheet
            } );
            window.Show();
            ( AppearancePreference Preference, PlatformColorValues? Platform )[] themes =
            [
                ( AppearancePreference.Light, null ),
                ( AppearancePreference.Dark, null ),
                ( AppearancePreference.Light, HighContrastPlatform( PlatformThemeVariant.Light ) ),
                ( AppearancePreference.Dark, HighContrastPlatform( PlatformThemeVariant.Dark ) )
            ];
            var faint = new List<string>();
            foreach ( var ( preference, platform ) in themes )
            {
                StudioAppearance.Show( preference, platform );
                Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();
                var background = ( ( ISolidColorBrush ) window.FindResource( window.ActualThemeVariant, "Studio.Surface" )! ).Color;
                var ink = ( ( ISolidColorBrush ) window.FindResource( window.ActualThemeVariant, "Studio.Foreground" )! ).Color;
                sheet.Background = new SolidColorBrush( background );
                foreach ( var scale in RenderScales )
                {
                    var pixels = RenderPixels( sheet, scale, out var stride );
                    foreach ( var ( id, size, glyph ) in cells )
                    {
                        var origin = glyph.TranslatePoint( default, sheet )!.Value;
                        var area = new PixelRect( ( int ) Math.Floor( origin.X * scale ),
                            ( int ) Math.Floor( origin.Y * scale ),
                            ( int ) Math.Ceiling( size * scale ),
                            ( int ) Math.Ceiling( size * scale ) );
                        var ( peak, mass ) = StrokeCoverage( pixels, stride, area, background, ink );
                        if ( peak < MinimumPeakStrokeCoverage || mass < size * scale * MinimumInkPerEdgePixel )
                        {
                            faint.Add( $"{window.ActualThemeVariant.Key} {id} {size}px {scale:0.#}x peak {peak:0.00} ink {mass:0.0}" );
                        }
                    }
                }
            }

            StudioAppearance.Show( AppearancePreference.Light );
            window.Close();
            Check( faint.Count == 0, faint.Count + " icon renderings are missing or too faint: " + string.Join( "; ", faint.Take( ReportedContrastFailures ) ) );
        } );
    }

    /// <summary>Platform settings whose color values a test changes, as the OS does when the user switches contrast.</summary>
    private sealed class ScriptedPlatformColors( PlatformColorValues initial ) : DefaultPlatformSettings
    {
        private PlatformColorValues _values = initial;

        public override PlatformColorValues GetColorValues() => _values;

        internal void Change( PlatformColorValues values )
        {
            _values = values;
            OnColorValuesChanged( values );
        }
    }

    /// <summary>The visual rendered at a display scale, as premultiplied BGRA bytes.</summary>
    private static byte[] RenderPixels( Visual visual, double scale, out int stride )
    {
        var size = new PixelSize( ( int ) Math.Ceiling( visual.Bounds.Width * scale ), ( int ) Math.Ceiling( visual.Bounds.Height * scale ) );
        using var bitmap = new RenderTargetBitmap( size, new Vector( 96 * scale, 96 * scale ) );
        bitmap.Render( visual );
        stride = size.Width * BytesPerPixel;
        var pixels = new byte[ stride * size.Height ];
        var handle = GCHandle.Alloc( pixels, GCHandleType.Pinned );
        try
        {
            bitmap.CopyPixels( new PixelRect( size ), handle.AddrOfPinnedObject(), pixels.Length, stride );
        }
        finally
        {
            handle.Free();
        }

        return pixels;
    }

    /// <summary>How far the strongest pixel of an area moves from the background toward the ink, and the summed coverage in pixels.</summary>
    private static ( double Peak, double Ink ) StrokeCoverage( byte[] pixels, int stride, PixelRect area, Color background, Color ink )
    {
        ( byte Background, byte Ink )[] channels = [ ( background.B, ink.B ), ( background.G, ink.G ), ( background.R, ink.R ) ];
        var channel = Array.FindIndex( channels, entry => Math.Abs( entry.Ink - entry.Background ) == channels.Max( item => Math.Abs( item.Ink - item.Background ) ) );
        var ( from, to ) = channels[ channel ];
        var peak = 0d;
        var total = 0d;
        for ( var y = area.Y; y < area.Bottom && y * stride < pixels.Length; y ++ )
        {
            for ( var x = area.X; x < area.Right && x * BytesPerPixel < stride; x ++ )
            {
                var coverage = ( pixels[ y * stride + x * BytesPerPixel + channel ] - from ) / ( double ) ( to - from );
                peak = Math.Max( peak, coverage );
                total += Math.Clamp( coverage, 0, 1 );
            }
        }

        return ( peak, total );
    }
}
