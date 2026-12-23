using Avalonia.Styling;
using Path = Avalonia.Controls.Shapes.Path;

namespace Vipl.BookProof.App.Tests;

public sealed partial class ShellChecks
{
    private static readonly ( string Name, ThemeVariant Variant )[] CatalogThemes =
    [
        ( "light", ThemeVariant.Light ),
        ( "dark", ThemeVariant.Dark ),
        ( "graphite", StudioThemes.Graphite ),
        ( "warmlight", StudioThemes.WarmLight ),
        ( "highcontrastlight", StudioThemes.HighContrastLight ),
        ( "highcontrastdark", StudioThemes.HighContrastDark )
    ];

    /// <summary>
    /// Issue #399: the styles of a disabled command name only Button, so a disabled toggle and the icon of a disabled split button look
    /// available. The correction changes approved pictures and waits for the owner. Every other problem fails, and so does an entry
    /// that no longer occurs in each theme: the correction removes this list.
    /// </summary>
    private static readonly string[] KnownCatalogProblems =
    [
        "Ribbon, large toggle looks the same when it is Disabled", "Ribbon, large toggle keeps the color of an available icon when it is disabled",
        "Ribbon, compact toggle looks the same when it is Disabled", "Ribbon, compact toggle keeps the color of an available icon when it is disabled",
        "Ribbon, icon only toggle looks the same when it is Disabled", "Ribbon, icon only toggle keeps the color of an available icon when it is disabled",
        "Ribbon, check box looks the same when it is Disabled",
        "Ribbon, split button keeps the color of an available icon when it is disabled"
    ];

    /// <summary>Renders the shared controls in each state and application theme (#399, section 2).</summary>
    internal void CaptureComponentCatalog( GuiCaptureReport report )
    {
        foreach ( var ( theme, catalog ) in ShowCatalogs() )
        {
            report.Add( catalog.Window, "component-catalog-" + theme, "component-catalog", theme );
            catalog.Window.Close();
        }
    }

    // Issue #399, acceptance "Component catalog ... available" and section 2 ("displays each supported component variant and state under
    // each application theme", "consistent hover, focus, disabled, checked"): a state that looks like the normal control, a fault of the
    // layout report or an icon of another size in one variant fails here, in the shared control itself. The primary command keeps its
    // surface while hovered or pressed (StudioStates.axaml), and high contrast has one surface color, so hovering changes nothing there.
    [ AvaloniaFact( DisplayName = "The component catalog shows each state of every shared control distinctly in each application theme, without a layout fault" ) ]
    public void ComponentCatalogShowsDistinctStates()
    {
        var problems = new List<string>();
        foreach ( var ( theme, catalog ) in ShowCatalogs() )
        {
            problems.AddRange( GuiCaptureReport.Faults( catalog.Window ).Select( fault => theme + ": " + fault ) );
            foreach ( var variant in catalog.Samples.GroupBy( sample => sample.Key.Variant ) )
            {
                var looks = variant.ToDictionary( sample => sample.Key.State, sample => Look( sample.Value ) );
                problems.AddRange( looks.Where( look => look.Key != "Normal" && !KeepsItsLook( theme, variant.Key, look.Key ) && look.Value.SequenceEqual( looks[ "Normal" ] ) )
                    .Select( look => $"{theme}: {variant.Key} looks the same when it is {look.Key}" ) );
                var ink = InkOf( catalog.Samples[ ( variant.Key, "Normal" ) ] );
                if ( ink.Length > 0 && InkOf( catalog.Samples[ ( variant.Key, "Disabled" ) ] ).Intersect( ink ).Any() )
                {
                    problems.Add( $"{theme}: {variant.Key} keeps the color of an available icon when it is disabled" );
                }

                var icons = variant.Select( sample => string.Join( " ", Icons( sample.Value ) ) ).Where( sizes => sizes.Length > 0 ).Distinct().ToArray();
                if ( icons.Length > 1 )
                {
                    problems.Add( $"{theme}: {variant.Key} changes its icon size: {string.Join( " | ", icons )}" );
                }
            }
            catalog.Window.Close();
        }

        var known = CatalogThemes.SelectMany( theme => KnownCatalogProblems.Select( problem => theme.Name + ": " + problem ) ).ToArray();
        Assert.True( problems.All( known.Contains ), string.Join( Environment.NewLine, problems.Except( known ) ) );
        Assert.True( known.All( problems.Contains ), "These known problems are gone, so their entries must go: " + string.Join( Environment.NewLine, known.Except( problems ) ) );
        return;

        static bool KeepsItsLook( string theme, string variant, string state ) => state == "Hover" && theme.StartsWith( "highcontrast", StringComparison.Ordinal )
            || state is "Hover" or "Pressed" && variant == "Ribbon, primary";

        static IEnumerable<Path> Glyphs( Control sample ) => sample.GetVisualDescendants()
            .OfType<Path>()
            .Where( path => path.IsEffectivelyVisible && path.Classes.Contains( StudioClasses.Icon ) );

        static string[] InkOf( Control sample ) => [ .. Glyphs( sample ).Select( path => path.Stroke!.ToString()! ).Distinct() ];

        static IEnumerable<string> Icons( Control sample ) => Glyphs( sample ).Select( path => ( ( Control ) path.Parent! ).Bounds.Size.ToString() );
    }

    /// <summary>The pixels of the control with its surroundings, because a focus ring is drawn outside the control.</summary>
    private static byte[] Look( Control sample )
    {
        const int ring = 4;
        var window = ( Window ) TopLevel.GetTopLevel( sample )!;
        var pixels = RenderPixels( window, 1, out var stride );
        var origin = sample.TranslatePoint( default, window )!.Value;
        var ( left, top ) = ( ( int ) origin.X - ring, ( int ) origin.Y - ring );
        var ( width, height ) = ( ( int ) sample.Bounds.Width + 2 * ring, ( int ) sample.Bounds.Height + 2 * ring );
        return [ .. Enumerable.Range( top, height ).SelectMany( row => pixels.AsSpan( row * stride + left * BytesPerPixel, width * BytesPerPixel ).ToArray() ) ];
    }

    private IEnumerable<( string Theme, ComponentCatalog Catalog )> ShowCatalogs()
    {
        Track( new StudioWindow( ScriptedRuntime(), "edit", mockup: true ) );
        foreach ( var ( theme, variant ) in CatalogThemes )
        {
            var catalog = new ComponentCatalog();
            Track( catalog.Window ).RequestedThemeVariant = variant;
            catalog.Window.Show();
            Dispatcher.UIThread.RunJobs();
            catalog.ShowStates();
            Dispatcher.UIThread.RunJobs();
            catalog.Window.UpdateLayout();
            yield return ( theme, catalog );
        }
    }
}
