using System.Formats.Tar;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using System.Xml.Linq;

namespace Vipl.BookProof.Packaging;

/// <summary>Assembles the already published desktop files without rebuilding the application or resolving packages.</summary>
internal sealed class DesktopPackage( string root )
{
    internal string Create( string runtime, string version, string publish, string output )
    {
        using var platforms = JsonDocument.Parse( File.ReadAllBytes( Path.Combine( root, "build/desktop-runtimes.json" ) ) );
        if ( platforms.RootElement.EnumerateArray().All( item => item.GetString() != runtime ) )
        {
            throw new ArgumentException( "Unknown desktop runtime.", nameof( runtime ) );
        }
        if ( !Version.TryParse( version, out var parsed ) || parsed.Revision < 0 || version.Any( c => c != '.' && !char.IsAsciiDigit( c ) )
                    || new[]
                    {
                        parsed.Major, parsed.Minor, parsed.Build, parsed.Revision
                    }.Any( part => part > 65534 ) )
        {
            throw new ArgumentException( "Expected a four-part distribution version with .NET-compatible components.", nameof( version ) );
        }
        var name = $"BookProof-{version}-{runtime}";
        if ( runtime.StartsWith( "win-", StringComparison.Ordinal ) )
            return WindowsExecutable( publish, output, name );
        if ( OperatingSystem.IsWindows() )
        {
            throw new PlatformNotSupportedException( "Build Unix archives on a Unix host to preserve executable permissions." );
        }
        var mac = runtime.StartsWith( "osx-", StringComparison.Ordinal );
        var extension = mac ? ".dylib" : ".so";
        foreach ( var file in new[]
        {
            "BookProof", "BookProof.dll", "BookProof.runtimeconfig.json", "samples/revision.epub", "licenses/SkiaSharp-THIRD-PARTY-NOTICES.txt",
            "libhostfxr" + extension, "libpdfium" + extension, "libSkiaSharp" + extension
        } )
        {
            if ( !File.Exists( Path.Combine( publish, file ) ) )
            {
                throw new InvalidDataException( $"Incomplete self-contained publish for {runtime}. Missing {file}." );
            }
        }

        var temporary = Directory.CreateTempSubdirectory( "bookproof-package-" );
        try
        {
            var staging = temporary.CreateSubdirectory( name ).FullName;
            var binaries = mac ? Path.Combine( staging, "BookProof.app/Contents/MacOS" ) : staging;
            foreach ( var file in Directory.EnumerateFiles( publish, "*", SearchOption.AllDirectories ) )
            {
                var destination = Path.Combine( binaries, Path.GetRelativePath( publish, file ) );
                Directory.CreateDirectory( Path.GetDirectoryName( destination )! );
                File.Copy( file, destination );
            }
            const UnixFileMode executable = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute |
                UnixFileMode.GroupRead | UnixFileMode.GroupExecute | UnixFileMode.OtherRead | UnixFileMode.OtherExecute;
            File.SetUnixFileMode( Path.Combine( binaries, "BookProof" ), executable );
            WriteNotices( staging );
            var instructions = mac ? new MacBundle( root, staging ).Prepare( parsed, version ) : LinuxLauncher( staging );
            File.SetUnixFileMode( Path.Combine( staging, "BookProof.sh" ), executable );
            File.WriteAllText( Path.Combine( staging, "START-HERE.txt" ), $"""
                BookProof {version} - {runtime}

                Extract the entire archive before starting. .NET installation is not required.
                {instructions}
                This build opens the new workspace UI by default. No preview flag is required.
                Use --demo to load the included samples. See README.md for editing and workspace controls.
                Look for BookProof-crash-*.txt and BookProof-error-*.txt beside the application or in the local BookProof/CrashReports folder.
                """ + "\n" );
            Directory.CreateDirectory( output );
            var archive = Path.Combine( output, name + ( mac ? ".zip" : ".tar.gz" ) );
            using ( var stream = File.Create( archive ) )
            {
                if ( mac )
                {
                    ZipFile.CreateFromDirectory( staging, stream, CompressionLevel.Optimal, true );
                }
                else
                {
                    using var compressed = new GZipStream( stream, CompressionLevel.Optimal );
                    TarFile.CreateFromDirectory( staging, compressed, true );
                }
            }
            File.WriteAllText( archive + ".sha256", $"{Digest( archive )}  {Path.GetFileName( archive )}\n" );
            return archive;
        }
        finally
        {
            temporary.Delete( true );
        }
    }

    internal static string Digest( string file )
    {
        using var stream = File.OpenRead( file );
        return Convert.ToHexStringLower( SHA256.HashData( stream ) );
    }

    private static string WindowsExecutable( string publish, string output, string name )
    {
        var binary = Path.Combine( publish, "BookProof.exe" );
        using var input = File.OpenRead( binary );
        if ( input.ReadByte() != 'M' || input.ReadByte() != 'Z' )
        {
            throw new InvalidDataException( "Missing Windows executable." );
        }
        if ( Directory.EnumerateFiles( publish, "*", SearchOption.AllDirectories ).Any( file =>
                    file.EndsWith( ".dll", StringComparison.OrdinalIgnoreCase ) || file.EndsWith( ".runtimeconfig.json", StringComparison.OrdinalIgnoreCase )
                    || file.EndsWith( ".deps.json", StringComparison.OrdinalIgnoreCase ) ) )
        {
            throw new InvalidDataException( "Windows publish still requires external runtime files." );
        }
        Directory.CreateDirectory( output );
        var target = Path.Combine( output, name + ".exe" );
        File.Copy( binary, target, true );
        return target;
    }

    private static string LinuxLauncher( string staging )
    {
        File.WriteAllText( Path.Combine( staging, "BookProof.sh" ), """
            #!/bin/sh
            set -eu
            cd "$(CDPATH= cd -- "$(dirname -- "$0")" && pwd)"
            exec "./BookProof" "$@"
            """ + "\n" );
        return "Run ./BookProof.sh on an X11/XWayland desktop (glibc, fontconfig and X11 libraries required).";
    }

    private void WriteNotices( string staging )
    {
        foreach ( var name in new[] { "LICENSE", "THIRD-PARTY-NOTICES.md", "README.md" } )
        {
            File.Copy( Path.Combine( root, name ), Path.Combine( staging, name ), true );
        }
        File.Copy( Path.Combine( root, "src/BookProof.UI/Assets/Fonts/LICENSE.txt" ), Path.Combine( staging, "FONT-LICENSE.txt" ), true );
        var props = XDocument.Load( Path.Combine( root, "src/BookProof.Print/PeachPDF.Notices.props" ) );
        var resources = props.Descendants( "EmbeddedResource" ).Select( item => new
        {
            Name = item.Attribute( "LogicalName" )!.Value[ "BookProof.Bundled.".Length .. ],
            File = Path.Combine( root, "external/PeachPDF", item.Attribute( "Include" )!.Value[ "$(PeachPdfRoot)".Length .. ] )
        } );
        foreach ( var group in resources.OrderBy( item => item.Name, StringComparer.Ordinal ).GroupBy( item => item.Name.Split( '#' )[ 0 ] ) )
        {
            var parts = group.Select( item => File.ReadAllText( item.File ) ).ToArray();
            File.WriteAllText( Path.Combine( staging, group.Key ),
                parts.Length == 1 ? parts[ 0 ] : string.Join( "\n\n", parts.Select( text => text.Trim() ) ) + "\n" );
        }
    }
}
