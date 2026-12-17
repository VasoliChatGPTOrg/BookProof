using Vipl.BookProof.Zotero.Desktop.Localization;
using Vipl.BookProof.Zotero.Localization;
using System.ComponentModel;
using System.Diagnostics;
using System.Text;
using Vipl.BookProof.Core.Localization;

namespace Vipl.BookProof.Zotero.Desktop;

/// <summary>
/// Keeps secrets in the Secret Service of the Linux desktop session (GNOME Keyring, KWallet, KeePassXC and others) through
/// libsecret's <c>secret-tool</c> client, so the application links no native library. An item carries the attributes
/// <c>application=BookProof</c>, <c>service</c> and <c>account</c> of its identity, so the store reads, replaces and
/// removes only BookProof's own items. The secret travels on the client's standard input and output, never in its
/// arguments, environment or a file. Without the client or a running Secret Service the store keeps nothing.
/// </summary>
internal sealed class SecretServiceCredentialStore : ICredentialStore
{
    internal const string ToolName = "secret-tool";

    /// <summary>How long the availability check may take; the check reads no secret and shows no prompt.</summary>
    private static readonly TimeSpan AvailabilityTimeout = TimeSpan.FromSeconds( 10 );

    /// <summary>How long one request may take, including a prompt in which the user unlocks the keyring.</summary>
    private static readonly TimeSpan RequestTimeout = TimeSpan.FromMinutes( 2 );

    /// <summary>The attributes of an item no one stores, looked up only to learn whether the Secret Service answers.</summary>
    private static readonly string[] AvailabilityProbe = [ "lookup", "application", CredentialIdentity.Product, "service", "availability-check", "account", "none" ];

    private static readonly UTF8Encoding SecretEncoding = new( encoderShouldEmitUTF8Identifier: false );

    private readonly Func<ProcessStartInfo>? _createClient;
    private readonly Lazy<Task<CredentialStoreAvailability>> _availability;

    /// <param name="createClient">Fresh launch settings for the selected <c>secret-tool</c> client, or null when none is installed.</param>
    internal SecretServiceCredentialStore( Func<ProcessStartInfo>? createClient )
    {
        _createClient = createClient;
        _availability = new( CheckAvailabilityAsync );
    }

    /// <summary>Only system clients may receive secrets. A user-controlled PATH must never select the executable.</summary>
    internal static Func<ProcessStartInfo>? FindTool( Func<string, bool> exists )
    {
        const string primary = "/usr/bin/" + ToolName;
        const string fallback = "/bin/" + ToolName;
        const string local = "/usr/local/bin/" + ToolName;
        if ( exists( primary ) )
            return static () => new( primary );
        if ( exists( fallback ) )
            return static () => new( fallback );
        if ( exists( local ) )
            return static () => new( local );
        return null;
    }

    /// <summary>Asks the Secret Service once per store whether it answers; the answer stands for the rest of the session.</summary>
    public Task<CredentialStoreAvailability> AvailabilityAsync( CancellationToken ct ) => _availability.Value.WaitAsync( ct );

    public async Task<string?> ReadAsync( CredentialIdentity identity, CancellationToken ct )
    {
        var answer = await RequestAsync( [ "lookup", .. Attributes( identity ) ], null, ct );
        if ( answer.ExitCode == 0 )
            return answer.Output;
        // The client exits with 1 and says nothing when no item matches.
        return answer.Complained ? throw NativeCredentialStore.Refused( answer.ExitCode ) : null;
    }

    public async Task WriteAsync( CredentialIdentity identity, string secret, CancellationToken ct )
    {
        var answer = await RequestAsync( [ "store", "--label=" + identity.QualifiedName, .. Attributes( identity ) ], secret, ct );
        if ( answer.ExitCode != 0 )
        {
            throw NativeCredentialStore.Refused( answer.ExitCode );
        }
    }

    public async Task DeleteAsync( CredentialIdentity identity, CancellationToken ct )
    {
        var answer = await RequestAsync( [ "clear", .. Attributes( identity ) ], null, ct );
        if ( answer.ExitCode != 0 && answer.Complained )
        {
            throw NativeCredentialStore.Refused( answer.ExitCode );
        }
    }

    private static string[] Attributes( CredentialIdentity identity ) =>
        [ "application", CredentialIdentity.Product, "service", identity.Service, "account", identity.Account ];

    /// <summary>
    /// The store is available when the client runs and answers a lookup without complaint: found or not found. A missing
    /// client, a session without a bus or a bus without a Secret Service makes it complain or fail to start.
    /// </summary>
    private async Task<CredentialStoreAvailability> CheckAvailabilityAsync()
    {
        if ( _createClient is null )
            return CredentialStoreAvailability.SecretServiceMissing;
        try
        {
            var answer = await RunAsync( _createClient(), AvailabilityProbe, null, AvailabilityTimeout, CancellationToken.None );
            return answer.ExitCode is 0 or 1 && !answer.Complained ? CredentialStoreAvailability.Available : CredentialStoreAvailability.SecretServiceMissing;
        }
        catch ( CredentialStoreException )
        {
            return CredentialStoreAvailability.SecretServiceMissing;
        }
    }

    private async Task<ToolAnswer> RequestAsync( string[] arguments, string? input, CancellationToken ct )
    {
        if ( _createClient is null || await AvailabilityAsync( ct ) != CredentialStoreAvailability.Available )
        {
            throw new CredentialStoreException( ZoteroErrors.CredentialStoreUnavailable );
        }
        return await RunAsync( _createClient(), arguments, input, RequestTimeout, ct );
    }

    /// <summary>What the client printed on its standard output, and whether it wrote anything to its error output.</summary>
    private readonly record struct ToolAnswer( int ExitCode, string Output, bool Complained );

    /// <summary>
    /// Runs the client without a shell and gives it <paramref name="input"/> on its standard input. A client that does
    /// not finish within <paramref name="timeout"/> or whose request is cancelled is stopped. Its error output is only
    /// tested for content, never kept, so no message of the client reaches a log.
    /// </summary>
    private static async Task<ToolAnswer> RunAsync( ProcessStartInfo start, IEnumerable<string> arguments, string? input, TimeSpan timeout, CancellationToken ct )
    {
        start.UseShellExecute = false;
        start.RedirectStandardInput = true;
        start.RedirectStandardOutput = true;
        start.RedirectStandardError = true;
        start.StandardInputEncoding = SecretEncoding;
        start.StandardOutputEncoding = SecretEncoding;
        start.CreateNoWindow = true;
        foreach ( var argument in arguments )
        {
            start.ArgumentList.Add( argument );
        }

        using var process = new Process();
        try
        {
            process.StartInfo = start;
            if ( !process.Start() )
            {
                throw new CredentialStoreException( ZoteroErrors.CredentialStoreUnavailable );
            }
        }
        catch ( Win32Exception error )
        {
            throw new CredentialStoreException( ZoteroErrors.CredentialStoreUnavailable, innerException: error );
        }

        using var limit = CancellationTokenSource.CreateLinkedTokenSource( ct );
        limit.CancelAfter( timeout );
        try
        {
            var output = process.StandardOutput.ReadToEndAsync( limit.Token );
            var errors = process.StandardError.ReadToEndAsync( limit.Token );
            if ( input is not null )
            {
                await process.StandardInput.WriteAsync( input.AsMemory(), limit.Token );
            }

            process.StandardInput.Close();
            await process.WaitForExitAsync( limit.Token );
            return new( process.ExitCode, await output, ( await errors ).Length > 0 );
        }
        catch ( OperationCanceledException ) when ( !ct.IsCancellationRequested )
        {
            Stop( process );
            throw new CredentialStoreException( ZoteroDesktopErrors.CredentialStoreTimedOut );
        }
        catch ( OperationCanceledException )
        {
            Stop( process );
            throw;
        }
        catch ( IOException error )
        {
            Stop( process );
            throw new CredentialStoreException( ZoteroDesktopErrors.CredentialStoreRefused, innerException: error );
        }
    }

    private static void Stop( Process process )
    {
        try
        {
            process.Kill( entireProcessTree: true );
        }
        catch ( InvalidOperationException )
        {
            // The client has already exited.
        }
    }
}
