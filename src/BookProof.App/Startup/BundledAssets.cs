using System.Text;

namespace Vipl.BookProof.App.Startup;

internal static class BundledAssets
{
    internal static readonly string[] LicenseNames = [ "LICENSE", "THIRD-PARTY-NOTICES.md", "FONT-LICENSE.txt" ];

    private static byte[] Read( string name )
    {
        using var stream = typeof( App ).Assembly.GetManifestResourceStream( "BookProof.Bundled." + name ) ?? throw new InvalidDataException( UiText.Format( UiText.MissingBundledResource, name ) );
        using var bytes = new MemoryStream();
        stream.CopyTo( bytes );
        return bytes.ToArray();
    }

    internal static byte[] Sample( string name ) => Read( "Samples." + name );

    internal static byte[] Font() => Read( "DejaVuSerif.ttf" );

    internal static string License( string name ) => Encoding.UTF8.GetString( Read( name ) );
}
