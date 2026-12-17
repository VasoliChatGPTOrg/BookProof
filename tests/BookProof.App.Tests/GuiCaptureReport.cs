using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Avalonia.Automation;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Media.Imaging;

namespace Vipl.BookProof.App.Tests;

/// <summary>Writes rendered frames, their control reports and one manifest that an agent can read without a display.</summary>
internal sealed class GuiCaptureReport
{
    private const string ManifestName = "manifest.json";
    private const int SchemaVersion = 1;
    // Borders and focus adorners overlap their hosts by a pixel or two on purpose.
    private const double ClipTolerance = 2;
    private static readonly JsonSerializerOptions Indented = new()
    {
        WriteIndented = true
    };

    private readonly string _directory;
    private readonly JsonArray _captures = [];
    private readonly HashSet<string> _names = new( StringComparer.Ordinal );

    internal GuiCaptureReport( string directory )
    {
        _directory = Path.GetFullPath( directory );
        Directory.CreateDirectory( _directory );
    }

    /// <summary>Saves one surface as a PNG with the bounds and states of its named and interactive controls.</summary>
    internal void Add( TopLevel surface, string name, string kind, string theme )
    {
        if ( !_names.Add( name ) )
        {
            throw new InvalidOperationException( "Duplicate capture name " + name );
        }

        using var bitmap = surface.CaptureRenderedFrame() ?? throw new InvalidOperationException( "No rendered frame for " + name );
        bitmap.Save( Path.Combine( _directory, name + ".png" ), PngBitmapEncoderOptions.Default );

        var controls = Describe( surface );
        var report = new JsonObject
        {
            [ "name" ] = name,
            [ "surface" ] = surface.GetType().Name,
            [ "controls" ] = controls
        };
        File.WriteAllText( Path.Combine( _directory, name + ".tree.json" ), report.ToJsonString( Indented ) );

        // TD-75 (#621): the node overload adds the node; the generic Add<T> is the reflection-based one for arbitrary values.
        _captures.Add( ( JsonNode ) new JsonObject
        {
            [ "name" ] = name,
            [ "kind" ] = kind,
            [ "theme" ] = theme,
            [ "image" ] = name + ".png",
            [ "tree" ] = name + ".tree.json",
            [ "pixelWidth" ] = bitmap.PixelSize.Width,
            [ "pixelHeight" ] = bitmap.PixelSize.Height,
            [ "logicalWidth" ] = surface.ClientSize.Width,
            [ "logicalHeight" ] = surface.ClientSize.Height,
            [ "renderScaling" ] = surface.RenderScaling,
            [ "controls" ] = controls.Count,
            [ "clippedControls" ] = Count( controls, "clipped" ),
            [ "unnamedInteractiveControls" ] = Count( controls, "unnamed" )
        } );
    }

    internal void Save()
    {
        var manifest = new JsonObject
        {
            [ "schema" ] = SchemaVersion,
            [ "renderer" ] = "Avalonia.Headless + Skia",
            [ "avalonia" ] = typeof( Control ).Assembly.GetName().Version?.ToString(),
            [ "culture" ] = CultureInfo.CurrentUICulture.Name,
            [ "captures" ] = _captures
        };
        File.WriteAllText( Path.Combine( _directory, ManifestName ), manifest.ToJsonString( Indented ) );
        Console.WriteLine( $"{_captures.Count} captures in {_directory}" );
        foreach ( var frame in _captures )
        {
            var clipped = frame![ "clippedControls" ]!.GetValue<int>();
            var unnamed = frame[ "unnamedInteractiveControls" ]!.GetValue<int>();
            if ( clipped > 0 || unnamed > 0 )
            {
                Console.WriteLine( $"{frame[ "name" ]}: {clipped} clipped, {unnamed} unnamed interactive controls" );
            }
        }
    }

    private static int Count( JsonArray controls, string flag ) => controls.Count( control => control![ flag ]?.GetValue<bool>() == true );

    /// <summary>The clipped or unnamed controls of a surface, each named with its type, identity, bounds and clipping ancestor.</summary>
    internal static string[] Faults( TopLevel surface ) => Describe( surface )
        .Where( control => control![ "clipped" ]!.GetValue<bool>() || control[ "unnamed" ]!.GetValue<bool>() )
        .Select( control => control![ "type" ] + " " + ( control[ "name" ] ?? control[ "automationName" ] ?? control[ "text" ] ) + " " + control[ "bounds" ]!.ToJsonString()
            + ( control[ "clipped" ]!.GetValue<bool>() ? " clipped by " + control[ "clippedBy" ] : " unnamed" ) )
        .ToArray();

    /// <summary>The named and interactive controls of a surface with their bounds, states and layout findings.</summary>
    internal static JsonArray Describe( TopLevel surface )
    {
        var controls = new JsonArray();
        var reported = surface.GetVisualDescendants()
            .OfType<Control>()
            .Where( control => control is { IsEffectivelyVisible: true, Bounds: { Width: > 0, Height: > 0 } } )
            .Where( control => !IsScrollPart( control ) && ( IsInteractive( control ) || Identity( control ) is not null ) );

        foreach ( var control in reported )
        {
            if ( ScreenBounds( control, surface ) is not { } bounds )
                continue;
            var visible = VisibleBounds( control, surface, bounds, out var clippedBy, out var scrollable );
            var clipped = bounds.Width - visible.Width > ClipTolerance || bounds.Height - visible.Height > ClipTolerance;
            var node = new JsonObject
            {
                [ "type" ] = control.GetType().Name,
                [ "name" ] = control.Name,
                [ "automationId" ] = AutomationProperties.GetAutomationId( control ),
                [ "automationName" ] = AutomationProperties.GetName( control ),
                [ "text" ] = Text( control ),
                [ "bounds" ] = Numbers( bounds ),
                [ "visibleBounds" ] = Numbers( visible ),
                [ "enabled" ] = control.IsEffectivelyEnabled,
                [ "focused" ] = control.IsFocused,
                [ "classes" ] = string.Join( ' ', control.Classes ),
                [ "clipped" ] = clipped && !scrollable,
                [ "scrolledOut" ] = clipped && scrollable,
                [ "clippedBy" ] = clipped ? clippedBy : null,
                [ "unnamed" ] = NeedsName( control ) && AccessibleName( control ) is null
            };
            if ( Checked( control ) is { } isChecked )
            {
                node[ "checked" ] = isChecked;
            }
            controls.Add( ( JsonNode ) node );
        }
        return controls;
    }

    /// <summary>Commands and inputs need a name of their own; list and tree items speak through their content.</summary>
    private static bool NeedsName( Control control ) =>
        control is Button or ToggleButton or MenuItem or ComboBox or TextBox or Slider && control.TemplatedParent is null or SplitButton;

    private static bool IsScrollPart( Control control ) => control.TemplatedParent is ScrollBar or Track or Slider;

    private static bool IsInteractive( Control control ) =>
        control is Button or ToggleButton or MenuItem or ComboBox or TabItem or TextBox or Slider or ListBoxItem or TreeViewItem;

    /// <summary>Template parts repeat in every control and identify nothing by themselves.</summary>
    private static string? Identity( Control control )
    {
        var name = control.Name is { Length: > 0 } declared && !declared.StartsWith( "PART_", StringComparison.Ordinal ) && control.TemplatedParent is null ? declared : null;
        string?[] candidates = [ name, AutomationProperties.GetAutomationId( control ), AutomationProperties.GetName( control ) ];
        return candidates.FirstOrDefault( candidate => !string.IsNullOrWhiteSpace( candidate ) );
    }

    // Issue #399 (a93641e0): the control report gives every control the name assistive technology reads. Issue #500 (TD-53):
    // the walk to the owning split button is a loop instead of a call of the method on that button.
    private static string? AccessibleName( Control control )
    {
        // The two halves of a split button speak with the name of the button they belong to.
        for ( var speaker = control; speaker is not null; speaker = speaker.TemplatedParent as SplitButton )
        {
            string?[] candidates = [ AutomationProperties.GetName( speaker ), Text( speaker ), ToolTip.GetTip( speaker ) as string ];
            if ( candidates.FirstOrDefault( candidate => !string.IsNullOrWhiteSpace( candidate ) ) is { } name )
            {
                return name;
            }
        }

        return null;
    }

    private static string? Text( Control control ) => control switch
    {
        TextBlock block => block.Text,
        HeaderedContentControl { Header: string header } => header,
        HeaderedSelectingItemsControl { Header: string header } => header,
        ContentControl { Content: string content } => content,
        ContentControl { Content: TextBlock content } => content.Text,
        _ => null
    };

    private static bool? Checked( Control control ) => control switch
    {
        ToggleButton toggle => toggle.IsChecked,
        MenuItem { ToggleType: not MenuItemToggleType.None } item => item.IsChecked,
        TabItem tab => tab.IsSelected,
        ListBoxItem item => item.IsSelected,
        _ => null
    };

    /// <summary>Intersects a control with every clipping ancestor; scroll viewports clip deliberately.</summary>
    private static Rect VisibleBounds( Control control, TopLevel surface, Rect bounds, out string? clippedBy, out bool scrollable )
    {
        var visible = bounds;
        clippedBy = null;
        scrollable = false;
        foreach ( var ancestor in control.GetVisualAncestors().OfType<Control>().Where( ancestor => ancestor.ClipToBounds ) )
        {
            if ( ScreenBounds( ancestor, surface ) is not { } clipBounds )
                continue;
            var clip = visible.Intersect( clipBounds );
            if ( clip == visible )
                continue;
            visible = clip;
            clippedBy ??= ancestor.Name ?? ancestor.GetType().Name;
            scrollable |= ancestor is ScrollContentPresenter || ancestor.FindAncestorOfType<ScrollViewer>() is not null;
        }

        var inside = visible.Intersect( new Rect( surface.ClientSize ) );
        if ( inside != visible )
        {
            clippedBy ??= surface.GetType().Name;
        }
        return inside;
    }

    // Issue #573: a single view lays a phone's workspace out at its minimum size and scales it down, so a control's place on
    // the surface includes the transforms of its ancestors; without one this is its translated layout rectangle.
    private static Rect? ScreenBounds( Visual control, TopLevel surface ) =>
        control.TransformToVisual( surface ) is { } transform ? new Rect( control.Bounds.Size ).TransformToAABB( transform ) : null;

    private static JsonArray Numbers( Rect bounds ) =>
        [ Math.Round( bounds.X, 1 ),
            Math.Round( bounds.Y, 1 ),
            Math.Round( bounds.Width, 1 ),
            Math.Round( bounds.Height, 1 ) ];
}
