using System.Formats.Tar;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using System.Xml.Linq;
using Vipl.BookProof.Packaging;
using Xunit;

namespace Vipl.BookProof.Build.Tests;

public sealed class DesktopPackageTests : IDisposable
{
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory( "desktop-package-" );
    private const string Version = "1.2.3.45";
    private readonly DesktopPackage _package = new( Repository.Root );

    public void Dispose() => _root.Delete( true );

    // #673. Windows downloads are standalone executable files without a sidecar or checksum.
    [ Theory ]
    [ InlineData( "win-x64" ) ]
    [ InlineData( "win-arm64" ) ]
    [ InlineData( "win-x86" ) ]
    public void WindowsDownloadsAreStandalone( string runtime )
    {
        var publish = _root.CreateSubdirectory( runtime ).FullName;
        var output = Path.Combine( _root.FullName, "downloads" );
        File.WriteAllText( Path.Combine( publish, "BookProof.exe" ), "MZapphost" );
        var file = _package.Create( runtime, Version, publish, output );
        Assert.Equal( $"BookProof-{Version}-{runtime}.exe", Path.GetFileName( file ) );
        Assert.Equal( "MZapphost", File.ReadAllText( file ) );
        Assert.Single( Directory.GetFiles( output ) );
        File.WriteAllText( Path.Combine( publish, "pdfium.dll" ), "native dependency" );
        Assert.Throws<InvalidDataException>( () => _package.Create( runtime, Version, publish, output ) );
    }

    // #673 ("Ship the notices of Skia, HarfBuzz and .NET with every download"). The Qodana container of server run 2675 states the package
    // folder without its last slash, and the build then looked for the notices in a folder that does not exist.
    [ Theory( DisplayName = "The notices of the packages are found whether or not the package folder ends in a slash" ) ]
    [ InlineData( "/packages" ) ]
    [ InlineData( "/packages/" ) ]
    public async Task PackageNoticesAreFound( string packages )
    {
        var output = await Repository.RunAsync( Repository.Root, 0, "dotnet", "msbuild", "build/PackageNotices.props", "-nologo", "-p:NuGetPackageRoot=" + packages, "-getItem:PackageNotice" );
        using var items = JsonDocument.Parse( output );
        var notices = items.RootElement.GetProperty( "Items" ).GetProperty( "PackageNotice" ).EnumerateArray().Select( item => item.GetProperty( "Identity" ).GetString()! ).ToArray();
        // #675, #673. PDFium supplies its notices in the matching upstream release.
        var bundled = Assert.Single( notices, notice => Path.GetFileName( notice ) == "PDFium-NOTICES.txt" );
        var version = XElement.Load( Path.Combine( Repository.Root, "Directory.Build.props" ) ).Descendants( "PdfiumVersion" ).Single().Value;
        Assert.StartsWith( $"PDFium {version} ", await File.ReadAllTextAsync( bundled, TestContext.Current.CancellationToken ), StringComparison.Ordinal );
        Assert.Equal( 4, notices.Length );
        Assert.All( notices.Where( notice => notice != bundled ), notice => Assert.Matches( "^/packages[^a-z](skiasharp|microsoft)[.]", notice ) );
    }

    // #673. Fail before creating an unsafe filename or distributing an incomplete publish.
    [ Fact ]
    public void InvalidInputsAreRejected()
    {
        // #675. The framework supplies the localized diagnostic and identifies the rejected packaging input.
        const string unknown = "linux-unknown";
        var unsupported = Assert.Throws<ArgumentOutOfRangeException>( "runtime", () => _package.Create( unknown, Version, _root.FullName, _root.FullName ) );
        Assert.Equal( unknown, unsupported.ActualValue );
        foreach ( var version in new[] { "../unsafe", "0.3.0", "0.3.0.65535" } )
        {
            var invalid = Assert.Throws<ArgumentOutOfRangeException>( "version", () => _package.Create( "win-x64", version, _root.FullName, _root.FullName ) );
            Assert.Equal( version, invalid.ActualValue );
        }
        Assert.Throws<InvalidDataException>( () => _package.Create( "linux-x64", Version, _root.FullName, _root.FullName ) );
    }

    // #522 and #673. Check executable permissions and the archive digest for each Unix distribution.
    [ Theory ]
    [ InlineData( "linux-x64" ) ]
    [ InlineData( "linux-arm64" ) ]
    [ InlineData( "osx-x64" ) ]
    [ InlineData( "osx-arm64" ) ]
    public void ArchivesAreCompleteAndLaunchable( string runtime )
    {
        Assert.SkipWhen( OperatingSystem.IsWindows(), "Archives require Unix permission bits." );
        Assert.SkipUnless( File.Exists( Path.Combine( Repository.Root, "external/PeachPDF/LICENSE" ) ), "Check out the PeachPDF submodule first." );
        var publish = _root.CreateSubdirectory( runtime );
        publish.CreateSubdirectory( "samples" );
        publish.CreateSubdirectory( "licenses" );
        foreach ( var file in new[]
        {
            "BookProof", "BookProof.dll", "BookProof.runtimeconfig.json", "samples/revision.epub", "licenses/SkiaSharp-THIRD-PARTY-NOTICES.txt",
            "licenses/PDFium-NOTICES.txt",
            "libhostfxr.so", "libpdfium.so", "libSkiaSharp.so", "libhostfxr.dylib", "libpdfium.dylib", "libSkiaSharp.dylib"
        } )
        {
            File.WriteAllText( Path.Combine( publish.FullName, file ), "payload" );
        }
        var fileName = _package.Create( runtime, Version, publish.FullName, _root.FullName );
        var hash = Convert.ToHexStringLower( SHA256.HashData( File.ReadAllBytes( fileName ) ) );
        Assert.Equal( $"{hash}  {Path.GetFileName( fileName )}\n", File.ReadAllText( fileName + ".sha256" ) );
        var directory = _root.CreateSubdirectory( "extracted" );
        var mac = runtime.StartsWith( "osx-", StringComparison.Ordinal );
        if ( mac )
        {
            ZipFile.ExtractToDirectory( fileName, directory.FullName );
        }
        else
        {
            using var source = File.OpenRead( fileName );
            using var gzip = new GZipStream( source, CompressionMode.Decompress );
            TarFile.ExtractToDirectory( gzip, directory.FullName, false );
        }
        var root = Assert.Single( directory.GetDirectories() ).FullName;
        var readme = File.ReadAllText( Path.Combine( root, "START-HERE.txt" ) );
        Assert.Contains( "new workspace UI by default", readme );
        Assert.Contains( "Justin Haygood", File.ReadAllText( Path.Combine( root, "PEACHPDF-LICENSE.txt" ) ) );
        Assert.Contains( "Hyphenation patterns", File.ReadAllText( Path.Combine( root, "PEACHPDF-THIRD-PARTY-LICENSES.md" ) ) );
        // #673 ("SBOM/licenses"): THIRD-PARTY-NOTICES.md promises the notices of the packages, and a publish without them is refused.
        var binaries = Path.Combine( root, runtime.StartsWith( "osx-", StringComparison.Ordinal ) ? "BookProof.app/Contents/MacOS" : "" );
        foreach ( var notice in new[] { "licenses/SkiaSharp-THIRD-PARTY-NOTICES.txt", "licenses/PDFium-NOTICES.txt" } )
        {
            Assert.True( File.Exists( Path.Combine( binaries, notice ) ) );
            var path = Path.Combine( publish.FullName, notice );
            File.Delete( path );
            Assert.Contains( notice, Assert.Throws<InvalidDataException>( () => _package.Create( runtime, Version, publish.FullName, _root.FullName ) ).Message, StringComparison.Ordinal );
            File.WriteAllText( path, "payload" );
        }
        var launcher = Path.Combine( root, "BookProof.sh" );
        if ( !OperatingSystem.IsWindows() )
        {
            Assert.True( File.GetUnixFileMode( launcher ).HasFlag( UnixFileMode.UserExecute ) );
            var binary = Path.Combine( root, mac ? "BookProof.app/Contents/MacOS/BookProof" : "BookProof" );
            Assert.True( File.GetUnixFileMode( binary ).HasFlag( UnixFileMode.UserExecute ) );
        }
        if ( mac )
        {
            CheckBundle( root, readme, File.ReadAllText( launcher ) );
        }
        else
        {
            Assert.Contains( "exec \"./BookProof\" \"$@\"", File.ReadAllText( launcher ) );
        }
    }

    private static void CheckBundle( string root, string readme, string script )
    {
        var plist = XDocument.Load( Path.Combine( root, "BookProof.app/Contents/Info.plist" ) );
        var properties = plist.Descendants( "key" ).ToDictionary( key => key.Value, key => key.ElementsAfterSelf().First().Value );
        Assert.Equal( "BookProof", properties[ "CFBundleExecutable" ] );
        Assert.Equal( Version, properties[ "BookProofBuildVersion" ] );
        Assert.Contains( MacBundle.Messages( Repository.Root, ".sr-Latn" )[ "MacLaunchReadme" ], readme );
        Assert.DoesNotContain( "@Mac", script );
        // #521: every language with text has its launch messages, Serbian in both scripts. The branch of the more specific
        // locale stands first, and English takes every other one.
        string[] branches = [ "        sr_Cyrl*|sr*@cyrillic)\n", "        sr*)\n", "        *)\n" ];
        string[] suffixes = [ ".sr-Cyrl", ".sr-Latn", "" ];
        var positions = branches.Zip( suffixes, ( branch, suffix ) => script.IndexOf( $"{branch}            prompt='{MacBundle.Messages( Repository.Root, suffix )[ "MacLaunchPermissionPrompt" ]}'\n", StringComparison.Ordinal ) ).ToArray();
        Assert.All( positions, position => Assert.True( position > 0 ) );
        Assert.Equal( positions.Order(), positions );
        var manifest = Path.Combine( root, MacBundle.Manifest );
        Assert.Contains( DesktopPackage.Digest( manifest ), script );
        var expected = Directory.GetFiles( Path.Combine( root, "BookProof.app" ), "*", SearchOption.AllDirectories )
            .Order( StringComparer.Ordinal ).Select( file => DesktopPackage.Digest( file ) + "  " + Path.GetRelativePath( root, file ) );
        Assert.Equal( expected, File.ReadLines( manifest ) );
    }
}
