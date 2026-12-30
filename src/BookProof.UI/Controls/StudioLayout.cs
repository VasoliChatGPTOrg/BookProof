using System.Globalization;

namespace Vipl.BookProof.UI.Controls;

/// <summary>Reads the geometry of dialogs and shared controls from the layout resources of the application's themes.</summary>
public static class StudioLayout
{
    private const string Prefix = "Studio.Layout.";

    public static double Number( string name, StyledElement? host = null )
    {
        var resource = Metric<double>( name, host );
        return double.IsFinite( resource ) && resource >= 0 ? resource : throw InvalidMetric( name );
    }

    public static T Metric<T>( string name, StyledElement? host = null )
    {
        var key = Prefix + name;
        // A host outside the application's tree finds nothing of its own; the application's value applies then.
        var resource = host?.FindResource( key ) is { } found && found != AvaloniaProperty.UnsetValue ? found : Application.Current?.FindResource( key );
        return resource is T value ? value : throw InvalidMetric( name );
    }

    /// <summary>
    /// The values that replace metrics for a form factor (#573). The shared layout and every module state those of their own metrics (#649).
    /// </summary>
    public static IEnumerable<KeyValuePair<object, object?>> Replacements( string name )
    {
        var values = Application.Current!.Styles
            .Select( style => style.TryGetResource( Prefix + name, null, out var found ) ? found : null )
            .OfType<ResourceDictionary>()
            .SelectMany( metrics => metrics )
            .ToList();
        return values.Count > 0 ? values : throw InvalidMetric( name );
    }

    /// <summary>Gives a metric another value for what stands inside a control.</summary>
    public static void Replace( StyledElement host, string name, object value ) => host.Resources[ Prefix + name ] = value;

    /// <summary>The width of a gallery that opens at a control, or what a narrow window leaves of it between two insets.</summary>
    public static double GalleryWidth( double width, double inset, Control? anchor ) => anchor is not null && TopLevel.GetTopLevel( anchor ) is { } window
        ? Math.Min( width, Math.Max( window.ClientSize.Width - 2 * inset, 0 ) )
        : width;

    public static RowDefinitions Rows( string name, StyledElement? host = null ) => new( Metric<string>( name, host ) );

    public static ColumnDefinitions Columns( string name, StyledElement? host = null ) => new( Metric<string>( name, host ) );

    private static InvalidDataException InvalidMetric( string name ) => new( string.Format( CultureInfo.CurrentCulture, ControlsText.InvalidLayoutMetric, Prefix + name ) );

    public static double Floating( Control host, string property )
    {
        var name = "FloatingToolWindow." + property;
        var value = Number( name, host );
        return value > 0 ? value : throw InvalidMetric( name );
    }
}
