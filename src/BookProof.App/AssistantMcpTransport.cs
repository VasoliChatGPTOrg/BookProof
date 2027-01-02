#if !SINGLE_VIEW
using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using Vipl.BookProof.Shell;

namespace Vipl.BookProof.App;

internal static class AssistantMcpTransport
{
    private static readonly TimeSpan ConnectTimeout = TimeSpan.FromSeconds( 3 );
    private static readonly TimeSpan DrainTimeout = TimeSpan.FromSeconds( 1 );

    // Keep the Unix socket path short. The name is for routing only, never authorization.
    private static readonly string Endpoint = "BookProof." + Convert.ToHexString( SHA256.HashData( Encoding.UTF8.GetBytes( Environment.UserName ) ).AsSpan( 0, 8 ) );

    public static Task ServeAsync( Func<string, AssistantRead, CancellationToken, Task<string?>> read, CancellationToken cancellationToken ) =>
        ServeAsync( Endpoint, read, cancellationToken );

    internal static async Task ServeAsync( string name, Func<string, AssistantRead, CancellationToken, Task<string?>> read, CancellationToken cancellationToken )
    {
        using var pipe = Listen( name );
        await pipe.WaitForConnectionAsync( cancellationToken ).ConfigureAwait( false );
        // A pending consent dialog must not keep the endpoint alive after the book closes.
        await AssistantMcpProtocol.RunAsync( pipe, pipe, ( actor, command, token ) =>
            read( actor, command, token ).WaitAsync( token ), cancellationToken ).ConfigureAwait( false );
    }

    private static NamedPipeServerStream Listen( string name )
    {
        const PipeOptions options = PipeOptions.Asynchronous | PipeOptions.FirstPipeInstance;
        if ( !OperatingSystem.IsWindows() )
            return new( name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, options | PipeOptions.CurrentUserOnly );

        // Windows can also route named pipes over SMB. Reject network logons even under the same account.
        using var identity = WindowsIdentity.GetCurrent();
        var user = identity.User ?? throw new UnauthorizedAccessException();
        PipeSecurity security = new();
        security.SetOwner( user );
        security.AddAccessRule( new( new SecurityIdentifier( WellKnownSidType.NetworkSid, null ), PipeAccessRights.FullControl, AccessControlType.Deny ) );
        security.AddAccessRule( new( user, PipeAccessRights.FullControl, AccessControlType.Allow ) );
        return NamedPipeServerStreamAcl.Create( name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, options, 0, 0, security );
    }

    public static async Task<int> BridgeAsync()
    {
        await using var input = Console.OpenStandardInput();
        await using var output = Console.OpenStandardOutput();
        return await BridgeAsync( Endpoint, input, output, CancellationToken.None ).ConfigureAwait( false );
    }

    internal static async Task<int> BridgeAsync( string name, Stream input, Stream output, CancellationToken cancellationToken )
    {
        using NamedPipeClientStream pipe = new( ".", name, PipeDirection.InOut, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly, TokenImpersonationLevel.Identification );
        using var shutdown = CancellationTokenSource.CreateLinkedTokenSource( cancellationToken );
        var token = shutdown.Token;
        try
        {
            await pipe.ConnectAsync( ConnectTimeout, token ).ConfigureAwait( false );
            // Redirected console handles may block synchronously and ignore cancellation.
            // The dedicated --mcp process must be free to exit when either peer goes away.
            var requests = Task.Run( () => RelayAsync( input, pipe, token ), token );
            var replies = Task.Run( () => RelayAsync( pipe, output, token ), token );
            var first = await Task.WhenAny( requests, replies ).WaitAsync( token ).ConfigureAwait( false );
            var status = await first.ConfigureAwait( false );
            if ( first == requests && status == 0 )
            {
                await Task.WhenAny( replies, Task.Delay( DrainTimeout, token ) ).ConfigureAwait( false );
                if ( replies.IsCompleted )
                    return await replies.ConfigureAwait( false );
            }
            return status;
        }
        catch ( Exception error ) when ( error is IOException or UnauthorizedAccessException or TimeoutException )
        {
            return 1;
        }
        finally
        {
            await shutdown.CancelAsync().ConfigureAwait( false );
        }
    }

    private static async Task<int> RelayAsync( Stream source, Stream destination, CancellationToken token )
    {
        try
        {
            await source.CopyToAsync( destination, token ).ConfigureAwait( false );
            return 0;
        }
        catch ( Exception error ) when ( error is IOException or ObjectDisposedException )
        {
            return 1;
        }
    }
}
#endif
