using System.Reflection;
using System.Text;
#if !SINGLE_VIEW
using Vipl.BookProof.Print;
#endif

namespace Vipl.BookProof.App.Startup;

internal static class BundledAssets
{
    private const string ResourcePrefix = "BookProof.Bundled.";

    /// <summary>What separates a notice's name from the name of one of its parts, which the notice joins in ordinal order.</summary>
    private const char PartSeparator = '#';

    private const string PartBreak = "\n\n";

    internal static readonly string[] LicenseNames =
        [ "LICENSE", "THIRD-PARTY-NOTICES.md", "FONT-LICENSE.txt", "PEACHPDF-LICENSE.txt", "PEACHPDF-THIRD-PARTY-LICENSES.md", "PACKAGE-LICENSES.txt" ];

    private static byte[] Read( string name, Assembly? assembly = null )
    {
        using var stream = ( assembly ?? typeof( App ).Assembly ).GetManifestResourceStream( ResourcePrefix + name )
            ?? throw new InvalidDataException( UiText.Format( UiText.MissingBundledResource, name ) );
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
        var assembly = LicenseSource( name );
        var parts = assembly.GetManifestResourceNames()
            .Where( resource => resource.StartsWith( partPrefix, StringComparison.Ordinal ) )
            .Order( StringComparer.Ordinal )
            .Select( resource => Encoding.UTF8.GetString( Read( resource[ ResourcePrefix.Length .. ], assembly ) ).Trim() )
            .ToArray();
        return parts.Length > 0 ? string.Join( PartBreak, parts ) + "\n" : Encoding.UTF8.GetString( Read( name, assembly ) );
    }

    private static Assembly LicenseSource( string name )
    {
#if !SINGLE_VIEW
        return name.StartsWith( "PEACHPDF-", StringComparison.Ordinal ) ? typeof( BookPrintService ).Assembly : typeof( App ).Assembly;
#else
        return typeof( App ).Assembly;
#endif
    }
}
