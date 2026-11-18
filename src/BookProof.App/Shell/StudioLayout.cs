namespace BookProof.App.Shell;

internal static class StudioLayout
{
    private const string FloatingPrefix = "Studio.Layout.FloatingToolWindow.";

    internal static double Floating( Control host, string property )
    {
        var key = FloatingPrefix + property;
        var resource = host.FindResource( key ) ?? Application.Current?.FindResource( key );
        return resource is double value && double.IsFinite( value ) && value > 0
            ? value : throw new InvalidDataException( UiText.Format( UiText.InvalidLayoutMetric, key ) );
    }
}
