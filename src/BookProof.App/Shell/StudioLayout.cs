namespace Vipl.BookProof.App.Shell;

internal static class StudioLayout
{
    private const string Prefix = "Studio.Layout.";

    internal static double Number( string name, StyledElement? host = null )
    {
        var resource = Metric<double>( name, host );
        return double.IsFinite( resource ) && resource >= 0 ? resource : throw InvalidMetric( name );
    }

    internal static T Metric<T>( string name, StyledElement? host = null )
    {
        var key = Prefix + name;
        var resource = host?.FindResource( key ) ?? Application.Current?.FindResource( key );
        return resource is T value ? value : throw InvalidMetric( name );
    }

    internal static RowDefinitions Rows( string name ) => new( Metric<string>( name ) );

    internal static ColumnDefinitions Columns( string name ) => new( Metric<string>( name ) );

    private static InvalidDataException InvalidMetric( string name ) => new( UiText.Format( UiText.InvalidLayoutMetric, Prefix + name ) );

    internal static double Floating( Control host, string property )
    {
        var name = "FloatingToolWindow." + property;
        var value = Number( name, host );
        return value > 0 ? value : throw InvalidMetric( name );
    }
}
