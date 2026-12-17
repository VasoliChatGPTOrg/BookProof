using System.Diagnostics;
using Vipl.BookProof.TestFixtures;

namespace Vipl.BookProof.Zotero.Desktop.Tests;

internal sealed class DesktopStoreSuite : BookFixtureSuite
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
    internal async Task<int> RunAsync()
    {
        await Test( "The Secret Service credential store finds secret-tool, reports a missing service, keeps secrets per identity only on standard streams, reports denial and stops cancelled requests",
            async () =>
        {
            var folder = Directory.CreateTempSubdirectory( "bookproof-secret-tool" );
            try
            {
                await CheckStoreAsync( folder.FullName );
            }
            finally
            {
                folder.Delete( true );
            }
        } );
        return Complete();
    }

    private static async Task CheckStoreAsync( string directory )
    {
        if ( OperatingSystem.IsWindows() )
            return;
        var tool = Path.Combine( directory, SecretServiceCredentialStore.ToolName );
        File.WriteAllText( tool, FakeSecretTool.ReplaceLineEndings( "\n" ) + "\n" );
        File.SetUnixFileMode( tool, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute );
        var log = Path.Combine( directory, "arguments.log" );
        var key = ZoteroWebConnection.KeyIdentity;
        var otherAccount = new CredentialIdentity( key.Service, "other-account" );
        const string Secret = "FakeSecret-Ključ-ž-0001";
        const string Replacement = "FakeSecret-Replacement-02";

        // #659. A user-writable directory containing a client must never intercept the Zotero key.
        Check( SecretServiceCredentialStore.FindTool( path => path == tool ) is null,
            "An untrusted secret-tool was selected" );
        Check( SecretServiceCredentialStore.FindTool( _ => true )?.Invoke().FileName == "/usr/bin/secret-tool",
            "The system secret-tool lost priority" );
        Check( SecretServiceCredentialStore.FindTool( path => path == "/bin/secret-tool" )?.Invoke().FileName == "/bin/secret-tool",
            "The system fallback was ignored" );
        // #659. Probes and requests must never share a mutable argument list.
        var client = SecretServiceCredentialStore.FindTool( path => path == "/usr/local/bin/secret-tool" )!;
        var probe = client();
        probe.ArgumentList.Add( "lookup" );
        var request = client();
        Check( request is { FileName: "/usr/local/bin/secret-tool", ArgumentList.Count: 0 } );
        var withoutTool = new SecretServiceCredentialStore( null );
        Check( await withoutTool.AvailabilityAsync( CancellationToken.None ) == CredentialStoreAvailability.SecretServiceMissing, "A store without secret-tool reports itself available" );
        Check( await RefusedAsync( withoutTool.WriteAsync( key, Secret, CancellationToken.None ) ), "A store without secret-tool accepted a secret" );

        // A session without a Secret Service is reported as such and keeps nothing.
        File.WriteAllText( Path.Combine( directory, "mode" ), "no-service" );
        var noService = new SecretServiceCredentialStore( () => new( tool ) );
        Check( await noService.AvailabilityAsync( CancellationToken.None ) == CredentialStoreAvailability.SecretServiceMissing && await RefusedAsync( noService.WriteAsync( key, Secret, CancellationToken.None ) )
               && !Directory.EnumerateFiles( directory, "item-*" ).Any(),
            "A session without a Secret Service reported itself available or kept a secret" );

        // With a service, secrets round-trip per identity, a write replaces, and removal leaves other identities alone.
        File.WriteAllText( Path.Combine( directory, "mode" ), "ok" );
        var store = new SecretServiceCredentialStore( () => new( tool ) );
        Check( await store.AvailabilityAsync( CancellationToken.None ) == CredentialStoreAvailability.Available, "A running Secret Service is not available" );
        Check( await store.ReadAsync( key, CancellationToken.None ) is null, "A missing item was read" );
        await store.WriteAsync( key, Secret, CancellationToken.None );
        await store.WriteAsync( otherAccount, "OtherAccountSecret000001", CancellationToken.None );
        Check( await store.ReadAsync( key, CancellationToken.None ) == Secret, "A stored secret did not round-trip unchanged" );
        await store.WriteAsync( key, Replacement, CancellationToken.None );
        Check( await store.ReadAsync( key, CancellationToken.None ) == Replacement, "A write did not replace the secret" );
        await store.DeleteAsync( key, CancellationToken.None );
        await store.DeleteAsync( key, CancellationToken.None );
        Check( await store.ReadAsync( key, CancellationToken.None ) is null && await store.ReadAsync( otherAccount, CancellationToken.None ) == "OtherAccountSecret000001",
            "Removal did not remove the secret, failed on a missing item or removed another identity's secret" );
        var arguments = File.ReadAllText( log );
        Check( !arguments.Contains( Secret, StringComparison.Ordinal ) && !arguments.Contains( Replacement, StringComparison.Ordinal )
               && arguments.Contains( "store --label=" + key.QualifiedName + " application BookProof service zotero-web-api account api-key", StringComparison.Ordinal ),
            "A secret was passed as an argument, or an item lacks BookProof's attributes: " + arguments );

        // A denied request is reported, never treated as a missing item.
        await store.WriteAsync( key, Secret, CancellationToken.None );
        File.WriteAllText( Path.Combine( directory, "mode" ), "deny" );
        Check( await RefusedAsync( store.ReadAsync( key, CancellationToken.None ) ) && await RefusedAsync( store.WriteAsync( key, Replacement, CancellationToken.None ) ) && await RefusedAsync( store.DeleteAsync( key, CancellationToken.None ) ),
            "A denied request was not reported" );

        // A request nobody answers is stopped when it is cancelled.
        File.WriteAllText( Path.Combine( directory, "mode" ), "hang" );
        using var cancel = new CancellationTokenSource( TimeSpan.FromMilliseconds( 300 ) );
        var watch = Stopwatch.StartNew();
        var hanging = store.ReadAsync( key, cancel.Token );
        try
        {
            await hanging;
        }
        catch ( OperationCanceledException ) when ( cancel.IsCancellationRequested )
        {
            // The original cancellation and time-bound assertions below distinguish cancellation from a normal response.
        }
        Check( hanging.IsCanceled && watch.Elapsed < TimeSpan.FromSeconds( 15 ), "A cancelled request was not stopped" );
    }

    private static async Task<bool> RefusedAsync( Task request )
    {
        try
        {
            await request;
            return false;
        }
        catch ( CredentialStoreException )
        {
            return true;
        }
    }
}
