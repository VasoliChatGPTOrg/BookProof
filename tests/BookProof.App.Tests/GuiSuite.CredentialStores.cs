using System.Diagnostics;

namespace Vipl.BookProof.App.Tests;

internal sealed partial class GuiSuite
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
    private void SecretServiceCredentialStoreChecks() => Test( "The Secret Service credential store finds secret-tool, reports a missing service, keeps secrets per identity only on standard streams, reports denial and stops cancelled requests",
        () =>
    {
        if ( OperatingSystem.IsWindows() )
            return;
        var directory = Directory.CreateDirectory( Path.Combine( TempDirectory, "secret-tool" ) ).FullName;
        var tool = Path.Combine( directory, SecretServiceCredentialStore.ToolName );
        File.WriteAllText( tool, FakeSecretTool.ReplaceLineEndings( "\n" ) + "\n" );
        File.SetUnixFileMode( tool, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute );
        var log = Path.Combine( directory, "arguments.log" );
        var key = ZoteroWebConnection.KeyIdentity;
        var otherAccount = new CredentialIdentity( key.Service, "other-account" );
        const string Secret = "FakeSecret-Ključ-ž-0001";
        const string Replacement = "FakeSecret-Replacement-02";

        // Only an absolute PATH entry that holds the client is used; without one the store keeps nothing.
        Check( SecretServiceCredentialStore.FindTool( string.Join( Path.PathSeparator, "relative", Path.Combine( directory, "missing" ), directory ) ) == tool
               && SecretServiceCredentialStore.FindTool( "secret-tool" ) is null && SecretServiceCredentialStore.FindTool( null ) is null,
            "secret-tool was not found on the absolute PATH entries only" );
        var withoutTool = new SecretServiceCredentialStore( null );
        Check( Completed( withoutTool.AvailabilityAsync( CancellationToken.None ) ) == CredentialStoreAvailability.SecretServiceMissing, "A store without secret-tool reports itself available" );
        Check( Refused( withoutTool.WriteAsync( key, Secret, CancellationToken.None ) ), "A store without secret-tool accepted a secret" );

        // A session without a Secret Service is reported as such and keeps nothing.
        File.WriteAllText( Path.Combine( directory, "mode" ), "no-service" );
        var noService = new SecretServiceCredentialStore( tool );
        Check( Completed( noService.AvailabilityAsync( CancellationToken.None ) ) == CredentialStoreAvailability.SecretServiceMissing && Refused( noService.WriteAsync( key, Secret, CancellationToken.None ) )
               && !Directory.EnumerateFiles( directory, "item-*" ).Any(),
            "A session without a Secret Service reported itself available or kept a secret" );

        // With a service, secrets round-trip per identity, a write replaces, and removal leaves other identities alone.
        File.WriteAllText( Path.Combine( directory, "mode" ), "ok" );
        var store = new SecretServiceCredentialStore( tool );
        Check( Completed( store.AvailabilityAsync( CancellationToken.None ) ) == CredentialStoreAvailability.Available, "A running Secret Service is not available" );
        Check( Completed( store.ReadAsync( key, CancellationToken.None ) ) is null, "A missing item was read" );
        Pump( store.WriteAsync( key, Secret, CancellationToken.None ) );
        Pump( store.WriteAsync( otherAccount, "OtherAccountSecret000001", CancellationToken.None ) );
        Check( Completed( store.ReadAsync( key, CancellationToken.None ) ) == Secret, "A stored secret did not round-trip unchanged" );
        Pump( store.WriteAsync( key, Replacement, CancellationToken.None ) );
        Check( Completed( store.ReadAsync( key, CancellationToken.None ) ) == Replacement, "A write did not replace the secret" );
        Pump( store.DeleteAsync( key, CancellationToken.None ) );
        Pump( store.DeleteAsync( key, CancellationToken.None ) );
        Check( Completed( store.ReadAsync( key, CancellationToken.None ) ) is null && Completed( store.ReadAsync( otherAccount, CancellationToken.None ) ) == "OtherAccountSecret000001",
            "Removal did not remove the secret, failed on a missing item or removed another identity's secret" );
        var arguments = File.ReadAllText( log );
        Check( !arguments.Contains( Secret, StringComparison.Ordinal ) && !arguments.Contains( Replacement, StringComparison.Ordinal )
               && arguments.Contains( "store --label=" + key.QualifiedName + " application BookProof service zotero-web-api account api-key", StringComparison.Ordinal ),
            "A secret was passed as an argument, or an item lacks BookProof's attributes: " + arguments );

        // A denied request is reported, never treated as a missing item.
        Pump( store.WriteAsync( key, Secret, CancellationToken.None ) );
        File.WriteAllText( Path.Combine( directory, "mode" ), "deny" );
        Check( Refused( store.ReadAsync( key, CancellationToken.None ) ) && Refused( store.WriteAsync( key, Replacement, CancellationToken.None ) ) && Refused( store.DeleteAsync( key, CancellationToken.None ) ),
            "A denied request was not reported" );

        // A request nobody answers is stopped when it is cancelled.
        File.WriteAllText( Path.Combine( directory, "mode" ), "hang" );
        using var cancel = new CancellationTokenSource( TimeSpan.FromMilliseconds( 300 ) );
        var watch = Stopwatch.StartNew();
        var hanging = store.ReadAsync( key, cancel.Token );
        Pump( hanging.ContinueWith( _ =>
        {
        }, TaskScheduler.Default ) );
        Check( hanging.IsCanceled && watch.Elapsed < TimeSpan.FromSeconds( 15 ), "A cancelled request was not stopped" );
        return;

        static bool Refused( Task request )
        {
            Pump( request.ContinueWith( _ =>
            {
            }, TaskScheduler.Default ) );
            return request.Exception?.InnerException is CredentialStoreException;
        }
    } );
}
