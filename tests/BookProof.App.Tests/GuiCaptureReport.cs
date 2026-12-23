using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Avalonia.Automation;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Media.Imaging;
using IconPath = Avalonia.Controls.Shapes.Path;

namespace Vipl.BookProof.App.Tests;

/// <summary>Writes rendered frames, their control reports and one manifest that an agent can read without a display.</summary>
internal sealed partial class GuiCaptureReport
{
    private const string ManifestName = "manifest.json";
    private const int SchemaVersion = 1;
    // Borders and focus adorners overlap their hosts by a pixel or two on purpose.
    private const double ClipTolerance = 2;
    /// <summary>The host exists only in the single-view build, and this file is compiled for both.</summary>
    private const string SingleViewHostName = "SingleViewHost";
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
            [ "unnamedInteractiveControls" ] = Count( controls, "unnamed" ),
            [ "overlappingControls" ] = controls.Count( control => control![ "overlaps" ] is not null ),
            [ "emptyControls" ] = Count( controls, "empty" )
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
            var overlapping = frame[ "overlappingControls" ]!.GetValue<int>();
            var empty = frame[ "emptyControls" ]!.GetValue<int>();
            if ( clipped + unnamed + overlapping + empty > 0 )
            {
                Console.WriteLine( $"{frame[ "name" ]}: {clipped} clipped, {unnamed} unnamed, {overlapping} overlapping, {empty} empty controls" );
            }
        }
    }

    private static int Count( JsonArray controls, string flag ) => controls.Count( control => control![ flag ]?.GetValue<bool>() == true );

    /// <summary>
    /// The clipped, unnamed, overlapping or empty controls of a surface, each named with its type, identity, bounds and the reason.
    /// </summary>
    internal static string[] Faults( TopLevel surface ) =>
    [
        .. Describe( surface )
            .Select( control => ( Control: control!, Reasons: string.Join( " and ", Reasons( control! ) ) ) )
            .Where( fault => fault.Reasons.Length > 0 )
            .Select( fault => fault.Control[ "type" ] + " " + ( fault.Control[ "name" ] ?? fault.Control[ "automationName" ] ?? fault.Control[ "text" ] ) + " "
                + fault.Control[ "bounds" ]!.ToJsonString() + " " + fault.Reasons )
    ];

    /// <summary>
    /// Issue #399: the lists of the Home tab are 27 DIP high instead of 24, so the second row of commands reaches 3 DIP (68 + 24 - 89) into
    /// these two captions, on the desktop and at the desktop size of the browser. The correction moves that row in approved pictures and
    /// waits for the owner. Every other fault fails, and so does an entry that no longer occurs: the correction removes this list.
    /// </summary>
    internal static readonly ImmutableHashSet<string> KnownRibbonFaults =
    [
        "Button Subscript [x,68,w,24] overlaps TextBlock Font", "TextBlock Font [x,89,w,13] overlaps Button Subscript",
        "Button Block properties [x,68,w,24] overlaps TextBlock Structure", "TextBlock Structure [x,89,w,13] overlaps Button Block properties"
    ];

    /// <summary>A fault without its place and width. They follow the width of the window, the row and the height do not.</summary>
    internal static string Placeless( string fault ) => FaultPlace().Replace( fault, "[x,$1,w," );

    [ GeneratedRegex( @"\[[^,]+,([^,]+),[^,]+," ) ]
    private static partial Regex FaultPlace();

    private static IEnumerable<string> Reasons( JsonNode control )
    {
        if ( control[ "clipped" ]!.GetValue<bool>() )
        {
            yield return "clipped by " + control[ "clippedBy" ];
        }

        if ( control[ "unnamed" ]!.GetValue<bool>() )
        {
            yield return "unnamed";
        }

        if ( control[ "overlaps" ] is { } other )
        {
            yield return "overlaps " + other;
        }

        if ( control[ "empty" ]!.GetValue<bool>() )
        {
            yield return "shows no icon or text";
        }
    }

    /// <summary>The named and interactive controls of a surface with their bounds, states and layout findings.</summary>
    internal static JsonArray Describe( TopLevel surface )
    {
        var controls = new JsonArray();
        var placed = new List<( Control Control, Rect Place, JsonNode Node )>();
        var reported = surface.GetVisualDescendants()
            .OfType<Control>()
            .Where( control => control is { IsEffectivelyVisible: true, Bounds: { Width: > 0, Height: > 0 } } )
            .Where( control => !IsScrollPart( control ) && ( IsInteractive( control ) || Identity( control ) is not null || control is TextBlock ) );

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
                [ "unnamed" ] = NeedsName( control ) && AccessibleName( control ) is null,
                [ "overlaps" ] = null,
                [ "empty" ] = ShowsNothing( control )
            };
            if ( Checked( control ) is { } isChecked )
            {
                node[ "checked" ] = isChecked;
            }
            if ( IsPlaced( control ) )
            {
                var place = control is TextBlock text ? visible.Intersect( InkBounds( text, surface ) ) : visible;
                if ( placed.FirstOrDefault( other => Collide( place, other.Place ) && !ShareLayers( control, other.Control ) ) is { Control: { } covered } collision )
                {
                    node[ "overlaps" ] = Label( covered );
                    collision.Node[ "overlaps" ] ??= Label( control );
                }
                placed.Add( ( control, place, node ) );
            }

            if ( control is not TextBlock || Identity( control ) is not null || node[ "overlaps" ] is not null )
            {
                controls.Add( ( JsonNode ) node );
            }
        }
        return controls;
    }

    /// <summary>
    /// Issue #399, section 4 ("unintended ... overlap", "account for intentionally overlapping layers"): commands, inputs and free
    /// texts need a place of their own. A text inside a command belongs to the command, and a template part to its control.
    /// </summary>
    private static bool IsPlaced( Control control ) => control.TemplatedParent is null && ( IsInteractive( control ) || control is TextBlock { Text.Length: > 0 } )
        && !control.GetVisualAncestors().OfType<Control>().Any( IsInteractive );

    private static bool Collide( Rect first, Rect second ) => first.Intersect( second ) is { Width: > ClipTolerance, Height: > ClipTolerance };

    /// <summary>
    /// Whether two controls lie over each other on purpose: a plain panel and a canvas stack their children, a z-index states an order,
    /// and the handle of a divider reaches over the panes at its sides. A single view shows its windows as layers of one host. The
    /// cells of a grid, a stack or a wrap panel are meant to stand beside each other.
    /// </summary>
    private static bool ShareLayers( Control first, Control second )
    {
        var shared = second.GetSelfAndVisualAncestors().ToHashSet();
        var branch = first.GetSelfAndVisualAncestors().TakeWhile( visual => !shared.Contains( visual ) ).LastOrDefault();
        if ( branch?.GetVisualParent() is not { } parent )
            return true;
        var other = second.GetSelfAndVisualAncestors().TakeWhile( visual => visual != parent ).LastOrDefault();
        return other is null || parent is Canvas || parent.GetType().Name == SingleViewHostName || parent.GetType() == typeof( Panel ) || branch.ZIndex != other.ZIndex
            || IsDividerHandle( branch ) || IsDividerHandle( other );
    }

    private static bool IsDividerHandle( Visual branch ) => branch is Control control && control.Classes.Contains( StudioClasses.DividerSync );

    /// <summary>The place of the drawn lines, because a text block is often stretched over its whole cell.</summary>
    private static Rect InkBounds( TextBlock text, TopLevel surface )
    {
        var lines = text.TextLayout.HitTestTextRange( 0, text.Text!.Length ).ToArray();
        return lines.Length == 0 || text.TransformToVisual( surface ) is not { } transform ? default
            : lines.Aggregate( ( all, line ) => all.Union( line ) ).Translate( new( text.Padding.Left, text.Padding.Top ) ).TransformToAABB( transform );
    }

    /// <summary>
    /// Issue #399, section 4 ("unintended empty icon cells"): a command without any content, or an icon whose geometry draws nothing.
    /// </summary>
    private static bool ShowsNothing( Control control ) => control.TemplatedParent is null && ( control is Button { Content: null or "" }
        || IsInteractive( control ) && control.GetVisualDescendants().OfType<IconPath>().Any( icon =>
            icon is { IsEffectivelyVisible: true, Data: not { Bounds: { Width: > 0 } or { Height: > 0 } } } && icon.Classes.Contains( StudioClasses.Icon ) ) );

    private static string Label( Control control ) => control.GetType().Name + " " + ( Identity( control ) ?? Text( control ) );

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
