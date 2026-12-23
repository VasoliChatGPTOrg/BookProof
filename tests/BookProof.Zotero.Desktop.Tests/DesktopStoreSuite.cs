using System.Diagnostics;
using Xunit;

namespace Vipl.BookProof.Zotero.Desktop.Tests;

public sealed class DesktopStoreSuite : IDisposable
{
    /// <summary>
    /// A stand-in for libsecret's <c>secret-tool</c> that keeps fake items in files beside it, so the Secret Service store's
    /// own process handling is exercised without a desktop keyring. The <c>mode</c> file chooses how it answers: <c>ok</c>,
    /// <c>no-service</c> (as without a Secret Service on the bus), <c>deny</c> (a locked item or a dismissed prompt) or
    /// <c>hang</c> (a prompt nobody answers). Every argument list it receives is appended to <c>arguments.log</c>.
    /// </summary>
    private const string FakeSecretTool = """
        #!/bin/sh
        dir=$(dirname "$0")
        mode=$(cat "$dir/mode")
        printf '%s\n' "$*" >> "$dir/arguments.log"
        if [ "$mode" = no-service ]; then
            echo "secret-tool: The name org.freedesktop.secrets was not provided by any .service files" >&2
            exit 1
        fi
        command=$1
        shift
        case "$1" in --label=*) shift ;; esac
        file="$dir/item-$(printf '%s' "$*" | tr -c 'A-Za-z0-9' '_')"
        case "$command" in
            lookup)
                [ -f "$file" ] || exit 1
                [ "$mode" = deny ] && { echo "secret-tool: Cannot get secret of a locked object" >&2; exit 1; }
                [ "$mode" = hang ] && { sleep 30; exit 1; }
                cat "$file" ;;
            store)
                [ "$mode" = deny ] && { echo "secret-tool: Prompt dismissed" >&2; exit 1; }
                cat > "$file" ;;
            clear)
                [ "$mode" = deny ] && { echo "secret-tool: Prompt dismissed" >&2; exit 1; }
                rm -f "$file" ;;
        esac
        """;

    // Issue #603 (Linux Secret Service through secret-tool, unavailable or denied store, no leaks, cancellable work): the
    // store finds the client only on absolute PATH entries, reports a session without a Secret Service as unavailable,
    // keeps, replaces, reads and removes a secret per identity through standard input and output only, reports a denied
    // request, and stops a request that is cancelled. This specifies the Linux store without a desktop keyring; the real
    // Secret Service could not be reached in the development container (docs/PLATFORMS.md records the evidence).
    // #659 and #385: preserve GuiSuite.CredentialStores and its fake process, with task awaits instead of pumping Studio.
    private const string Secret = "FakeSecret-Ključ-ž-0001";
    private const string Replacement = "FakeSecret-Replacement-02";
    private const string OtherSecret = "OtherAccountSecret000001";
    private static readonly CredentialIdentity Key = ZoteroWebConnection.KeyIdentity;
    private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory( "bookproof-secret-tool" );

    public void Dispose() => _folder.Delete( true );

    private void Mode( string value ) => File.WriteAllText( Path.Combine( _folder.FullName, "mode" ), value );

    private SecretServiceCredentialStore CreateStore( string mode )
    {
        var tool = Path.Combine( _folder.FullName, SecretServiceCredentialStore.ToolName );
        if ( OperatingSystem.IsWindows() )
        {
            Assert.Skip( "The fake secret-tool client requires a POSIX shell." );
        }
        else
        {
            File.WriteAllText( tool, FakeSecretTool.ReplaceLineEndings( "\n" ) + "\n" );
            File.SetUnixFileMode( tool, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute );
        }
        Mode( mode );
        return new( () => new( tool ) );
    }

    // #659. Only trusted system paths may supply a client. Every request gets fresh arguments.
    [ Fact ]
    public void ResolvesTrustedClients()
    {
        if ( OperatingSystem.IsWindows() )
        {
            Assert.Skip( "Secret Service client lookup requires Unix paths." );
        }
        var tool = Path.Combine( _folder.FullName, SecretServiceCredentialStore.ToolName );
        Assert.Null( SecretServiceCredentialStore.FindTool( path => path == tool ) );
        Assert.Equal( "/usr/bin/secret-tool", SecretServiceCredentialStore.FindTool( _ => true )?.Invoke().FileName );
        Assert.Equal( "/bin/secret-tool", SecretServiceCredentialStore.FindTool( path => path == "/bin/secret-tool" )?.Invoke().FileName );
        var client = SecretServiceCredentialStore.FindTool( path => path == "/usr/local/bin/secret-tool" )!;
        client().ArgumentList.Add( "lookup" );
        var request = client();
        Assert.Equal( "/usr/local/bin/secret-tool", request.FileName );
        Assert.Empty( request.ArgumentList );
    }

    // #603. Neither a missing client nor an absent bus service may accept credentials.
    [ Theory ]
    [ InlineData( true ) ]
    [ InlineData( false ) ]
    public async Task RejectsUnavailableStore( bool clientInstalled )
    {
        var token = TestContext.Current.CancellationToken;
        var store = clientInstalled ? CreateStore( "no-service" ) : new SecretServiceCredentialStore( null );
        Assert.Equal( CredentialStoreAvailability.SecretServiceMissing, await store.AvailabilityAsync( token ) );
        await Assert.ThrowsAnyAsync<CredentialStoreException>( () => store.WriteAsync( Key, Secret, token ) );
        Assert.Empty( _folder.EnumerateFiles( "item-*" ) );
    }

    // #603 and #385. Round trips and idempotent deletion must isolate accounts without logging secrets.
    [ Fact ]
    public async Task IsolatesAccounts()
    {
        var token = TestContext.Current.CancellationToken;
        var store = CreateStore( "ok" );
        Assert.Equal( CredentialStoreAvailability.Available, await store.AvailabilityAsync( token ) );
        await KeepsReplacesAndRemoves( store, () => CreateStore( "ok" ), Key, new( Key.Service, "other-account" ) );
        var arguments = await File.ReadAllTextAsync( Path.Combine( _folder.FullName, "arguments.log" ), token );
        Assert.DoesNotContain( Secret, arguments );
        Assert.DoesNotContain( Replacement, arguments );
        Assert.DoesNotContain( OtherSecret, arguments );
        Assert.Contains( "store --label=" + Key.QualifiedName + " application BookProof service zotero-web-api account api-key", arguments );
    }

    // #687, transferred from #603: "Verify native credential-store runtime on Windows/macOS/Linux" with replacement, removal, a restart and separate accounts. The other checks use a stand-in for one
    // of the three systems, so a wrong native call would show only at a reader. This one asks the store of the system that runs it, under accounts of its own that it removes again.
    [ Fact( DisplayName = "The credential store of this system keeps, replaces and removes a secret for one account at a time, also after a restart" ) ]
    public async Task StoreOfThisSystem()
    {
        var store = PlatformCredentialStores.Create();
        // #675 and #687. A session-only fallback must not turn a missing native provider into a successful skip.
        if ( OperatingSystem.IsMacOS() )
        {
            Assert.IsType<KeychainCredentialStore>( store );
        }
        else if ( OperatingSystem.IsWindows() )
        {
            Assert.IsType<WindowsCredentialStore>( store );
        }
        else if ( OperatingSystem.IsLinux() )
        {
            Assert.IsType<SecretServiceCredentialStore>( store );
        }
        var availability = await store.AvailabilityAsync( TestContext.Current.CancellationToken );
        Assert.SkipUnless( availability == CredentialStoreAvailability.Available, $"This system offers no credential store: {availability}" );
        const string service = "bookproof-check";
        CredentialIdentity account = new( service, Guid.NewGuid().ToString( "N" ) );
        CredentialIdentity other = new( service, Guid.NewGuid().ToString( "N" ) );
        try
        {
            await KeepsReplacesAndRemoves( store, PlatformCredentialStores.Create, account, other );
        }
        finally
        {
            await store.DeleteAsync( account, CancellationToken.None );
            await store.DeleteAsync( other, CancellationToken.None );
        }
    }

    /// <summary>What every available store does with the secrets of two accounts; <paramref name="restarted"/> opens the store again.</summary>
    private static async Task KeepsReplacesAndRemoves( ICredentialStore store, Func<ICredentialStore> restarted, CredentialIdentity account, CredentialIdentity other )
    {
        var token = TestContext.Current.CancellationToken;
        Assert.Null( await store.ReadAsync( account, token ) );
        await store.WriteAsync( account, Secret, token );
        await store.WriteAsync( other, OtherSecret, token );
        Assert.Equal( Secret, await store.ReadAsync( account, token ) );
        Assert.Equal( Secret, await restarted().ReadAsync( account, token ) );
        await store.WriteAsync( account, Replacement, token );
        Assert.Equal( Replacement, await store.ReadAsync( account, token ) );
        await store.DeleteAsync( account, token );
        await store.DeleteAsync( account, token );
        Assert.Null( await store.ReadAsync( account, token ) );
        Assert.Equal( OtherSecret, await store.ReadAsync( other, token ) );
    }

    // #603. An access denial must be distinguishable from a missing item.
    [ Fact ]
    public async Task ReportsDenials()
    {
        var token = TestContext.Current.CancellationToken;
        var store = CreateStore( "ok" );
        await store.WriteAsync( Key, Secret, token );
        Mode( "deny" );
        await Assert.ThrowsAnyAsync<CredentialStoreException>( () => store.ReadAsync( Key, token ) );
        await Assert.ThrowsAnyAsync<CredentialStoreException>( () => store.WriteAsync( Key, Replacement, token ) );
        await Assert.ThrowsAnyAsync<CredentialStoreException>( () => store.DeleteAsync( Key, token ) );
    }

    // #603. A prompt left unanswered must stop promptly when the caller cancels.
    [ Fact ]
    public async Task CancelsUnansweredPrompt()
    {
        var store = CreateStore( "ok" );
        await store.WriteAsync( Key, Secret, TestContext.Current.CancellationToken );
        Mode( "hang" );
        using var cancel = new CancellationTokenSource( TimeSpan.FromMilliseconds( 300 ) );
        var watch = Stopwatch.StartNew();
        var hanging = store.ReadAsync( Key, cancel.Token );
        await Assert.ThrowsAnyAsync<OperationCanceledException>( () => hanging );
        Assert.True( hanging.IsCanceled && watch.Elapsed < TimeSpan.FromSeconds( 15 ) );
    }
}
