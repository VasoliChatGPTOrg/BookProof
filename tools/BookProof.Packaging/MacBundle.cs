using System.Xml.Linq;

namespace Vipl.BookProof.Packaging;

/// <summary>Seals every final bundle file and uses the same launch messages as the application.</summary>
internal sealed class MacBundle( string root, string staging )
{
    internal const string Manifest = "BookProof.app.sha256";

    internal string Prepare( Version parsed, string version )
    {
        var contents = Path.Combine( staging, "BookProof.app/Contents" );
        Directory.CreateDirectory( Path.Combine( contents, "Resources" ) );
        var values = new Dictionary<string, string>
        {
            [ "CFBundleName" ] = "BookProof",
            [ "CFBundleDisplayName" ] = "BookProof",
            [ "CFBundleIdentifier" ] = "org.bookproof.desktop",
            [ "CFBundleExecutable" ] = "BookProof",
            [ "CFBundlePackageType" ] = "APPL",
            [ "CFBundleShortVersionString" ] = parsed.ToString( 3 ),
            [ "CFBundleVersion" ] = version.Split( '.' )[ ^ 1 ],
            [ "BookProofBuildVersion" ] = version,
            [ "LSMinimumSystemVersion" ] = "12.0"
        };
        var dictionary = new XElement( "dict" );
        foreach ( var ( key, value ) in values )
        {
            dictionary.Add( new XElement( "key", key ), new XElement( "string", value ) );
        }
        dictionary.Add( new XElement( "key", "NSHighResolutionCapable" ), new XElement( "true" ) );
        var plist = new XDocument( new XDocumentType( "plist", "-//Apple//DTD PLIST 1.0//EN", "http://www.apple.com/DTDs/PropertyList-1.0.dtd", null ),
            new XElement( "plist", new XAttribute( "version", "1.0" ), dictionary ) );
        File.WriteAllText( Path.Combine( contents, "Info.plist" ), plist.ToString() );
        File.WriteAllText( Path.Combine( contents, "PkgInfo" ), "APPL????" );
        var manifest = Path.Combine( staging, Manifest );
        var files = Directory.EnumerateFiles( Path.Combine( staging, "BookProof.app" ), "*", SearchOption.AllDirectories );
        File.WriteAllLines( manifest, files.Order( StringComparer.Ordinal ).Select( Checksum ) );
        var script = File.ReadAllText( Path.Combine( root, "scripts/packaging/macos-launcher.sh" ) )
            .Replace( "@MacIntegrityManifest@", Manifest, StringComparison.Ordinal )
            .Replace( "@MacIntegrityDigest@", DesktopPackage.Digest( manifest ), StringComparison.Ordinal );
        List<string> instructions = [];
        foreach ( var ( language, suffix ) in new[] { ( "en", "" ), ( "sr", ".sr-Latn" ) } )
        {
            var messages = Messages( root, suffix );
            instructions.Add( messages[ "MacLaunchReadme" ] );
            foreach ( var ( key, message ) in messages )
            {
                var quoted = "'" + message.Replace( "'", "'\"'\"'", StringComparison.Ordinal ) + "'";
                script = script.Replace( $"@{key}_{language}@", quoted, StringComparison.Ordinal );
            }
        }
        if ( script.Contains( "@Mac", StringComparison.Ordinal ) )
        {
            throw new InvalidDataException( "A macOS launch message is missing." );
        }
        File.WriteAllText( Path.Combine( staging, "BookProof.sh" ), script );
        return string.Join( "\n\n", instructions );
    }

    internal static Dictionary<string, string> Messages( string root, string suffix ) =>
        XDocument.Load( Path.Combine( root, "src/BookProof.App/Localization", $"UiText{suffix}.resx" ) )
            .Descendants( "data" ).Where( item => item.Attribute( "name" )!.Value.StartsWith( "MacLaunch", StringComparison.Ordinal ) )
            .ToDictionary( item => item.Attribute( "name" )!.Value, item => item.Element( "value" )!.Value );

    private string Checksum( string file )
    {
        var name = Path.GetRelativePath( staging, file );
        var escaped = name.Replace( "\\", "\\\\", StringComparison.Ordinal ).Replace( "\n", "\\n", StringComparison.Ordinal );
        return ( name == escaped ? "" : "\\" ) + DesktopPackage.Digest( file ) + "  " + escaped;
    }
}
