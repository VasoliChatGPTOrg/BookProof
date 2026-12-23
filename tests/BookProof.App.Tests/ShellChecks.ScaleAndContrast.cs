using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Styling;
using Vipl.BookProof.Shell;

namespace Vipl.BookProof.App.Tests;

public sealed partial class ShellChecks
{
    private const double IconGrid = 24;

    private const double IconStroke = 1.75;

    private const double IconCellPadding = 4;

    private const int IconSheetColumns = 16;

    // The strongest pixel of an icon moves at least this share of the way from the background to the ink, even for
    // a round dot at 16 px and 100 %, where the 1.75-unit stroke is 1.17 px wide.
    private const double MinimumPeakStrokeCoverage = 0.25;

    // Summed ink coverage, in whole pixels, for each rendered pixel of the icon's edge.
    private const double MinimumInkPerEdgePixel = 0.125;

    private static readonly double[] IconSizes = [ 16, 20, 24 ];

    private static readonly double[] RenderScales = [ 1, 1.5, 2 ];

    // #63 ("Exercise core workflows with keyboard, scaling"): a laptop at 150 % offers 1280 × 672 units to a window that asks for 1480 × 960
    // and for at least 680, so its status bar would stand behind the taskbar. The window that takes over in another language keeps the limits.
    [ AvaloniaFact( DisplayName = "The main window stays whole on a screen smaller than the size it asks for, also after a change of the interface language" ) ]
    public void MainWindowStaysOnScreen() => WithInterfaceLanguageRestored( () =>
    {
        var roomy = Track( new StudioWindow( ScriptedRuntime(), "edit" ) );
        var asked = ( roomy.Width, roomy.Height, roomy.MinWidth, roomy.MinHeight );
        App.PlaceMainWindow( roomy );
        roomy.Show();
        Assert.Equal( asked, ( roomy.Width, roomy.Height, roomy.MinWidth, roomy.MinHeight ) );

        var studio = Track( new StudioWindow( ScriptedRuntime(), "edit" ) );
        var area = studio.Screens.Primary!.WorkingArea;
        studio.Width = area.Width + 200;
        studio.Height = area.Height + 200;
        studio.MinHeight = area.Height + 100;
        App.PlaceMainWindow( studio ).Show();
        Pump( studio.WhenIdleAsync() );
        AssertWhole( studio );
        var successor = HandOver( studio, "interface-language-serbian" );
        AssertWhole( successor );
        successor.CloseTestSession();
        return;

        void AssertWhole( StudioWindow window ) => Assert.True( window.MinHeight <= area.Height
            && new PixelRect( window.Position, PixelSize.FromSize( window.ClientSize, window.RenderScaling ) ) == area,
            $"The window stands at {window.Position} with {window.ClientSize} and at least {window.MinHeight}, and the screen has {area}" );
    } );

    // #63 ("Exercise core workflows with keyboard, scaling"): the style editor asks for a height of 740 and a laptop has 728 or, enlarged, 672
    // units, so the buttons at its lower edge would stand behind the taskbar.
    [ AvaloniaFact( DisplayName = "A dialog taller than its screen keeps its buttons on the screen, and one with much content too" ) ]
    public void DialogsStayOnScreen()
    {
        var studio = StartupDemo();
        var area = studio.Screens.Primary!.WorkingArea;
        var resources = Application.Current!.Resources;
        const string height = "Studio.Layout.StyleEditorDialog.Height";
        const string smallest = "Studio.Layout.StyleEditorDialog.MinHeight";
        try
        {
            resources[ height ] = area.Height + 200d;
            resources[ smallest ] = area.Height + 100d;
            AssertWhole( new StyleEditorDialog( BookStyles.Defaults[ 0 ] ) );
        }
        finally
        {
            resources.Remove( height );
            resources.Remove( smallest );
        }
        AssertWhole( new RecoveryDialog( [ .. Enumerable.Range( 0, area.Height / 8 )
            .Select( hour => new RecoveryVersion( "", DateTimeOffset.UnixEpoch.AddHours( hour ), null, "revision.epub", 2, 1 ) ) ] ) );
        return;

        void AssertWhole( DialogView view )
        {
            var shown = DialogViewWindow.ShowAsync<object?>( studio, view );
            Dispatcher.UIThread.RunJobs();
            var dialog = studio.OwnedWindows.OfType<DialogViewWindow>().Single();
            var ( _, buttons ) = ShellActions( dialog );
            Assert.All( buttons,
                button => Assert.True( area.Contains( button.PointToScreen( new( button.Bounds.Width, button.Bounds.Height ) ) ),
                    $"{view.Title}: {button.Content} ends at {button.PointToScreen( new( button.Bounds.Width, button.Bounds.Height ) )} on a screen with {area}" ) );
            dialog.Close();
            Pump( shown );
        }
    }

    [ AvaloniaFact( DisplayName = "OS high contrast selects high-contrast Studio tokens for System, Light and Dark, keeps 7:1 text and leaves book bytes unchanged" ) ]
    public void OSHighContrastSelectsHighContrastStudioTokens()
    {
        var dark = HighContrastPlatform( PlatformThemeVariant.Dark );
        var light = HighContrastPlatform( PlatformThemeVariant.Light );
        var standard = new PlatformColorValues
        {
            ThemeVariant = PlatformThemeVariant.Dark
        };
        Assert.True( StudioThemes.Variant( AppearancePreference.System, dark ) == StudioThemes.HighContrastDark && StudioThemes.Variant( AppearancePreference.System, light ) == StudioThemes.HighContrastLight );
        Assert.True( StudioThemes.Variant( AppearancePreference.Light, dark ) == StudioThemes.HighContrastLight && StudioThemes.Variant( AppearancePreference.Dark, light ) == StudioThemes.HighContrastDark );
        Assert.True( StudioThemes.Variant( AppearancePreference.System, standard ) == ThemeVariant.Default && StudioThemes.Variant( AppearancePreference.Dark, standard ) == ThemeVariant.Dark );

        var studio = OpenBooks( Sample( "original.html" ), Sample( "revision.epub" ) );
        var revision = studio.Session.Project.After!;
        var bytes = Snapshot( revision );
        foreach ( var platform in new[] { dark, light } )
        {
            StudioAppearance.Show( AppearancePreference.System, platform );
            Dispatcher.UIThread.RunJobs();
            var variant = StudioThemes.Variant( AppearancePreference.System, platform );
            Assert.True( StudioAppearance.Current == AppearancePreference.System && studio.ActualThemeVariant == variant && StudioThemes.IsHighContrast( studio.ActualThemeVariant ),
                $"{variant.Key} was not shown for System" );
            foreach ( var mode in new[] { "mode-edit", "mode-compare" } )
            {
                Execute( studio, mode );
                studio.UpdateLayout();
                var failures = ContrastFailures( studio, EnhancedContrast ).Distinct().ToArray();
                Assert.True( failures.Length == 0, $"{variant.Key} {mode}: {failures.Length} elements below enhanced contrast: " + string.Join( "; ", failures.Take( ReportedContrastFailures ) ) );
            }
        }

        Assert.True( Preserved( revision, bytes ), "Switching to high contrast changed the book" );

        // A running workspace follows later OS changes into and out of high contrast for every preference; the
        // platform settings of the headless suite cannot raise them, so the change handler is called as they would.
        foreach ( var ( preference, changed, expected ) in new[]
        {
            ( AppearancePreference.Dark, light, StudioThemes.HighContrastDark ),
            ( AppearancePreference.Dark, standard, ThemeVariant.Dark ),
            ( AppearancePreference.System, light, StudioThemes.HighContrastLight ),
            ( AppearancePreference.System, standard, ThemeVariant.Default )
        } )
        {
            StudioAppearance.Show( preference, standard );
            StudioAppearance.PlatformColorsChanged( changed );
            Dispatcher.UIThread.RunJobs();
            Assert.True( Application.Current!.RequestedThemeVariant == expected && StudioAppearance.Current == preference,
                $"{preference} did not follow the OS to {expected.Key}" );
        }
        StudioAppearance.Show( AppearancePreference.Light );
        Assert.True( studio.ActualThemeVariant == ThemeVariant.Light );
    }

    // Issue #54 (THEME-10): every icon stays inside its 24-unit grid and draws visible strokes at each size and
    // scale in standard and high-contrast themes. Issue #503 (TD-56): the manifest ids come from ManifestIconIds,
    // so renaming the repository root member to RepositoryRoot leaves no copied block.
    [ AvaloniaFact( DisplayName = "Every icon stays inside its grid and draws visible strokes at 16, 20 and 24 pixels and 100, 150 and 200 percent in standard and high-contrast themes" ) ]
    public void EveryIconStaysInsideGrid()
    {
        var ids = ManifestIconIds();
        var pen = new Pen( Brushes.Black, IconStroke, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round );
        var grid = new Rect( 0, 0, IconGrid, IconGrid );
        var outside = ids.Where( id => !grid.Contains( StudioControls.IconGeometry( id ).GetRenderBounds( pen ) ) ).ToArray();
        Assert.True( outside.Length == 0, "Icons whose strokes leave the 24-unit grid and clip: " + string.Join( ", ", outside ) );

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
        Assert.True( faint.Count == 0, faint.Count + " icon renderings are missing or too faint: " + string.Join( "; ", faint.Take( ReportedContrastFailures ) ) );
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
