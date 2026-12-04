using System.Text;

namespace Vipl.BookProof.App.Startup;

internal static class BundledAssets
{
    private const string ResourcePrefix = "BookProof.Bundled.";

    /// <summary>What separates a notice's name from the name of one of its parts, which the notice joins in ordinal order.</summary>
    private const char PartSeparator = '#';

    private const string PartBreak = "\n\n";

    internal static readonly string[] LicenseNames =
        [ "LICENSE", "THIRD-PARTY-NOTICES.md", "FONT-LICENSE.txt", "PEACHPDF-LICENSE.txt", "PEACHPDF-THIRD-PARTY-LICENSES.md" ];

    private static byte[] Read( string name )
    {
        using var stream = typeof( App ).Assembly.GetManifestResourceStream( ResourcePrefix + name ) ?? throw new InvalidDataException( UiText.Format( UiText.MissingBundledResource, name ) );
        using var bytes = new MemoryStream();
        stream.CopyTo( bytes );
        return bytes.ToArray();
    }

    internal static byte[] Sample( string name ) => Read( "Samples." + name );

    internal static byte[] Font() => Read( "DejaVuSerif.ttf" );

    /// <summary>A licence or notice: one bundled text, or the parts a notice is bundled in, such as the notices of PeachPDF's libraries (#522).</summary>
    internal static string License( string name )
    {
        var partPrefix = ResourcePrefix + name + PartSeparator;
        var parts = typeof( App ).Assembly.GetManifestResourceNames()
            .Where( resource => resource.StartsWith( partPrefix, StringComparison.Ordinal ) )
            .Order( StringComparer.Ordinal )
            .Select( resource => Encoding.UTF8.GetString( Read( resource[ ResourcePrefix.Length .. ] ) ).Trim() )
            .ToArray();
        return parts.Length > 0 ? string.Join( PartBreak, parts ) + "\n" : Encoding.UTF8.GetString( Read( name ) );
    }
}
