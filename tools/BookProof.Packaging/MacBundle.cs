using System.Xml.Linq;
using Vipl.BookProof.Preferences;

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
        var languages = Languages( root ).Select( suffix => ( Suffix: suffix, Messages: Messages( root, suffix ) ) ).ToArray();
        script = script.Replace( "@MacLaunchLanguages@", string.Join( '\n', languages.Select( language => Branch( language.Suffix, language.Messages ) ) ), StringComparison.Ordinal );
        if ( script.Contains( "@Mac", StringComparison.Ordinal ) )
        {
            throw new InvalidDataException( "A macOS launch message is missing." );
        }
        File.WriteAllText( Path.Combine( staging, "BookProof.sh" ), script );
        return string.Join( "\n\n", languages.Reverse().Select( language => language.Messages[ "MacLaunchReadme" ] ) );
    }

    /// <summary>The variables of the launcher and the message each one holds.</summary>
    private static readonly ( string Variable, string Key )[] Variables =
    [
        ( "prompt", "MacLaunchPermissionPrompt" ), ( "terminal", "MacLaunchNeedsTerminal" ), ( "canceled", "MacLaunchCanceled" ),
        ( "failed", "MacLaunchPreparationFailed" ), ( "damaged", "MacLaunchIntegrityFailed" )
    ];

    /// <summary>
    /// The locale names of a catalog that names more than a language. A POSIX locale states no script, so sr means the Latin
    /// messages as before #521 unless it asks for Cyrillic, and a Chinese region stands for its script.
    /// </summary>
    private static readonly Dictionary<string, string> LocalePatterns = new( StringComparer.Ordinal )
    {
        [ "sr-Cyrl" ] = "sr_Cyrl*|sr*@cyrillic",
        [ "sr-Latn" ] = "sr*",
        [ "zh-Hans" ] = "zh|zh.*|zh_CN*|zh_SG*|zh_Hans*",
        [ "yue-Hant" ] = "yue*",
        [ "pnb-Arab" ] = "pnb*",
        [ "la-CLASSIC" ] = "la|la.*|la_*",
        [ "nb" ] = "nb|nb.*|nb_*|no|no.*|no_*"
    };

    private const string LanguageFolder = "languages";

    /// <summary>The catalogs with launch messages, English last, because its branch takes every other locale.</summary>
    private static string[] Languages( string root )
    {
        const string neutral = "UiText", extension = ".resx";
        return
        [
            .. Directory.EnumerateFiles( Path.Combine( root, "src/BookProof.App/Localization" ), neutral + ".*" + extension )
                .Select( file => Path.GetFileName( file )[ neutral.Length .. ^ extension.Length ] )
                .Concat( Directory.EnumerateFiles( Path.Combine( root, LanguageFolder ), "*" + InterfaceLanguageText.Extension ).Select( file => "." + Path.GetFileNameWithoutExtension( file ) ) )
                .Where( suffix => suffix.Length > 0 )
                .Order( StringComparer.Ordinal ),
            ""
        ];
    }

    /// <summary>One branch of the launcher's choice of language, or nothing for a language that no macOS locale names.</summary>
    private static string Branch( string suffix, Dictionary<string, string> messages )
    {
        var culture = suffix.TrimStart( '.' );
        var pattern = culture.Length == 0 ? "*" : LocalePatterns.GetValueOrDefault( culture, $"{culture}|{culture}.*|{culture}_*" );
        var assignments = Variables.Select( message => $"            {message.Variable}='{messages[ message.Key ].Replace( "'", "'\"'\"'", StringComparison.Ordinal )}'\n" );
        return $"        {pattern})\n{string.Concat( assignments )}            ;;";
    }

    /// <summary>
    /// The launch messages of a language, from its language file or, for English and Serbian, from the resources (#521). A message that
    /// a language file lacks is English.
    /// </summary>
    internal static Dictionary<string, string> Messages( string root, string suffix )
    {
        var file = Path.Combine( root, LanguageFolder, suffix.TrimStart( '.' ) + InterfaceLanguageText.Extension );
        if ( suffix.Length == 0 || !File.Exists( file ) )
        {
            return XDocument.Load( Path.Combine( root, "src/BookProof.App/Localization", $"UiText{suffix}.resx" ) )
                .Descendants( "data" ).Where( item => item.Attribute( "name" )!.Value.StartsWith( "MacLaunch", StringComparison.Ordinal ) )
                .ToDictionary( item => item.Attribute( "name" )!.Value, item => item.Element( "value" )!.Value );
        }
        var messages = Messages( root, "" );
        using StreamReader reader = new( file );
        foreach ( var ( key, text ) in InterfaceLanguageText.Read( reader ).Where( entry => entry.Key.StartsWith( "UiText.MacLaunch", StringComparison.Ordinal ) ) )
        {
            messages[ key[ "UiText.".Length .. ] ] = text;
        }
        return messages;
    }

    private string Checksum( string file )
    {
        var name = Path.GetRelativePath( staging, file );
        var escaped = name.Replace( "\\", @"\\", StringComparison.Ordinal ).Replace( "\n", "\\n", StringComparison.Ordinal );
        return ( name == escaped ? "" : "\\" ) + DesktopPackage.Digest( file ) + "  " + escaped;
    }
}
