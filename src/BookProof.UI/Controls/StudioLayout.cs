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
