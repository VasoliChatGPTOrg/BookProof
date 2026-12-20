using System.Diagnostics;
using Vipl.BookProof.Packaging;
using Xunit;

namespace Vipl.BookProof.Build.Tests;

// #628 and #673. Exercise the real launcher in an isolated Linux terminal with simulated macOS metadata.
public sealed class MacLauncherTests : IDisposable
{
    private readonly DirectoryInfo _temporary = Directory.CreateTempSubdirectory( "mac-launch-" );
    private readonly string _root;
    private readonly string _log;
    private readonly string _manifest;
    private readonly string _tools;

    public MacLauncherTests()
    {
        _root = _temporary.CreateSubdirectory( "package with spaces" ).FullName;
        _log = Path.Combine( _root, "launch.log" );
        _manifest = Path.Combine( _root, MacBundle.Manifest );
        _tools = _temporary.CreateSubdirectory( "tools" ).FullName;
        if ( !OperatingSystem.IsLinux() )
            return;
        File.WriteAllText( _log, "" );
        var binaries = Directory.CreateDirectory( Path.Combine( _root, "BookProof.app/Contents/MacOS" ) );
        Executable( Path.Combine( binaries.FullName, "BookProof" ), """
            echo app >> "$LOG"
            printf '%s\n' "$@"
            """ );
        foreach ( var name in new[]
        {
            "BookProof.dll", "libhostfxr.dylib", "Čitanje with spaces.txt", "back\\slash.txt", "line\nbreak.txt"
        } )
        {
            File.WriteAllText( Path.Combine( binaries.FullName, name ), "payload" );
        }
        new MacBundle( Repository.Root, _root ).Prepare( new( 1, 2, 3, 4 ), "1.2.3.4" );
        Executable( Path.Combine( _tools, "uname" ), "echo Darwin" );
        Executable( Path.Combine( _tools, "codesign" ), "exit 1" );
        Executable( Path.Combine( _tools, "xattr" ), """
            case "$1" in
              -pr) test "$QUARANTINED" = 1 && echo downloaded ;;
              -dr) echo "$*" >> "$LOG"; test "$FAIL" = 0 ;;
              *) exit 2 ;;
            esac
            """ );
    }

    public void Dispose() => _temporary.Delete( true );

    // #628. An approved or unquarantined bundle launches with its original arguments and never changes system policy.
    [ Theory ]
    [ InlineData( null, "" ) ]
    [ InlineData( "y", "" ) ]
    [ InlineData( "d", ".sr-Latn" ) ]
    public async Task LaunchPreservesArguments( string? answer, string suffix )
    {
        var ( code, output ) = await LaunchAsync( answer, answer is not null, suffix );
        Assert.Equal( 0, code );
        Assert.Contains( "--demo\nsource with spaces.xhtml\n", output );
        var log = await File.ReadAllLinesAsync( _log, TestContext.Current.CancellationToken );
        if ( answer is null )
        {
            Assert.Equal( [ "app" ], log );
        }
        else
        {
            Assert.Contains( MacBundle.Messages( Repository.Root, suffix )[ "MacLaunchPermissionPrompt" ], output );
            Assert.Equal( [ $"-dr com.apple.quarantine {_root}/BookProof.app", "app" ], log );
        }
    }

    // #628. Only explicit consent may prepare an intact app and a preparation failure must stop launch.
    [ Theory ]
    [ InlineData( null, "MacLaunchNeedsTerminal" ) ]
    [ InlineData( "n", "MacLaunchCanceled" ) ]
    [ InlineData( "y", "MacLaunchPreparationFailed" ) ]
    public async Task QuarantineRequiresSuccessfulConsent( string? answer, string key )
    {
        var ( code, output ) = await LaunchAsync( answer, true, fail: true );
        Assert.NotEqual( 0, code );
        Assert.Contains( MacBundle.Messages( Repository.Root, "" )[ key ], output );
        Assert.DoesNotContain( "app", await File.ReadAllLinesAsync( _log, TestContext.Current.CancellationToken ) );
        if ( answer != "y" )
        {
            Assert.Empty( await File.ReadAllTextAsync( _log, TestContext.Current.CancellationToken ) );
        }
    }

    // #673. Seal both executable and resources. An empty, partial or malformed manifest is not proof of integrity.
    [ Theory ]
    [ InlineData( "MacOS/BookProof" ) ]
    [ InlineData( "MacOS/BookProof.dll" ) ]
    [ InlineData( "MacOS/libhostfxr.dylib" ) ]
    [ InlineData( "Info.plist" ) ]
    [ InlineData( "missing-file" ) ]
    [ InlineData( "missing-manifest" ) ]
    [ InlineData( "empty" ) ]
    [ InlineData( "truncated" ) ]
    [ InlineData( "malformed" ) ]
    public async Task TamperingBlocksPreparation( string change )
    {
        Assert.SkipUnless( OperatingSystem.IsLinux(), "Uses the Linux script utility." );
        var contents = Path.Combine( _root, "BookProof.app/Contents" );
        switch ( change )
        {
            case "missing-file":
                File.Delete( Path.Combine( contents, "MacOS/BookProof.dll" ) );
                break;
            case "missing-manifest":
                File.Delete( _manifest );
                break;
            case "empty":
                await File.WriteAllTextAsync( _manifest, "", TestContext.Current.CancellationToken );
                break;
            case "truncated":
                await File.WriteAllTextAsync( _manifest, ( await File.ReadAllLinesAsync( _manifest, TestContext.Current.CancellationToken ) )[ 0 ] + "\n", TestContext.Current.CancellationToken );
                break;
            case "malformed":
                await File.AppendAllTextAsync( _manifest, "not a checksum\n", TestContext.Current.CancellationToken );
                break;
            default:
                await File.AppendAllTextAsync( Path.Combine( contents, change ), "changed", TestContext.Current.CancellationToken );
                break;
        }
        var ( code, output ) = await LaunchAsync( "y", true );
        Assert.NotEqual( 0, code );
        Assert.Contains( MacBundle.Messages( Repository.Root, "" )[ "MacLaunchIntegrityFailed" ], output );
        if ( change.Contains( '/' ) || change == "Info.plist" )
        {
            Assert.Contains( Path.GetFileName( change ), output );
        }
        Assert.Empty( await File.ReadAllTextAsync( _log, TestContext.Current.CancellationToken ) );
    }

    private static void Executable( string file, string text )
    {
        File.WriteAllText( file, "#!/bin/sh\n" + text + "\n" );
        if ( OperatingSystem.IsLinux() )
        {
            File.SetUnixFileMode( file, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute );
        }
    }

    private async Task<( int Code, string Output )> LaunchAsync( string? answer, bool quarantined, string suffix = "", bool fail = false )
    {
        Assert.SkipUnless( OperatingSystem.IsLinux(), "Uses the Linux script utility." );
        var start = new ProcessStartInfo( answer is null ? "/bin/sh" : "/usr/bin/script" )
        {
            WorkingDirectory = _root,
            RedirectStandardInput = true,
            RedirectStandardError = true,
            RedirectStandardOutput = true
        };
        string[] arguments = answer is null ? [ "BookProof.sh", "--demo", "source with spaces.xhtml" ]
            : [ "-qec", "/bin/sh BookProof.sh --demo 'source with spaces.xhtml'", "/dev/null" ];
        foreach ( var argument in arguments )
        {
            start.ArgumentList.Add( argument );
        }
        start.Environment[ "LOG" ] = _log;
        start.Environment[ "PATH" ] = _tools + ":/usr/bin:/bin";
        start.Environment[ "LC_ALL" ] = suffix.Length == 0 ? "C" : "sr_RS.UTF-8";
        start.Environment[ "QUARANTINED" ] = quarantined ? "1" : "0";
        start.Environment[ "FAIL" ] = fail ? "1" : "0";
        using var process = Process.Start( start )!;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource( TestContext.Current.CancellationToken );
        timeout.CancelAfter( TimeSpan.FromSeconds( 10 ) );
        var output = process.StandardOutput.ReadToEndAsync( timeout.Token );
        var error = process.StandardError.ReadToEndAsync( timeout.Token );
        if ( answer is not null )
        {
            await process.StandardInput.WriteLineAsync( answer );
        }
        process.StandardInput.Close();
        try
        {
            await process.WaitForExitAsync( timeout.Token );
        }
        finally
        {
            if ( !process.HasExited )
            {
                process.Kill( true );
            }
        }
        return ( process.ExitCode, ( await output + await error ).ReplaceLineEndings( "\n" ) );
    }
}
