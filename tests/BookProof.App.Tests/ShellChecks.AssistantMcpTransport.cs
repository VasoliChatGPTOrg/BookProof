using System.IO.Pipes;
using System.Text.Json;
using Vipl.BookProof.Shell;

namespace Vipl.BookProof.App.Tests;

// #725. Exercise the desktop bridge through real local pipes, including its lifetime when stdio is still open.
public sealed partial class ShellChecks
{
    private const string InitializeClient = """{"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"2025-11-25","capabilities":{},"clientInfo":{"name":"Test reader","version":"1"}}}""";
    private const string ClientReady = """{"jsonrpc":"2.0","method":"notifications/initialized"}""";
    private const string TitleRequest = """{"jsonrpc":"2.0","id":2,"method":"tools/call","params":{"name":"bookproof_book_title","arguments":{}}}""";

    [ Trait( "Category", "WindowsAcceptance" ) ]
    [ AvaloniaFact( DisplayName = "The local bridge returns only MCP responses and exits on desktop disconnect even while the reader keeps stdin open" ) ]
    public async Task DesktopDisconnectEndsBridge()
    {
        using var limit = PipeDeadline();
        var ct = limit.Token;
        var name = PipeName();
        var console = PipeName();
        using NamedPipeServerStream reader = new( console, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly );
        using NamedPipeClientStream stdio = new( ".", console, PipeDirection.InOut, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly );
        await Task.WhenAll( reader.WaitForConnectionAsync( ct ), stdio.ConnectAsync( ct ) );
        using StreamWriter requests = new( reader, leaveOpen: true )
        {
            AutoFlush = true
        };
        using StreamReader replies = new( reader, leaveOpen: true );
        using var desktop = CancellationTokenSource.CreateLinkedTokenSource( ct );
        var server = AssistantMcpTransport.ServeAsync( name, TestAssistantReadAsync, desktop.Token );
        var bridge = AssistantMcpTransport.BridgeAsync( name, stdio, stdio, ct );
        await requests.WriteLineAsync( InitializeClient.AsMemory(), ct );
        await requests.WriteLineAsync( ClientReady.AsMemory(), ct );
        await requests.WriteLineAsync( TitleRequest.AsMemory(), ct );
        using var handshake = JsonDocument.Parse( await replies.ReadLineAsync( ct ) ?? throw new EndOfStreamException() );
        Assert.Equal( 1, handshake.RootElement.GetProperty( "id" ).GetInt32() );
        using var response = JsonDocument.Parse( await replies.ReadLineAsync( ct ) ?? throw new EndOfStreamException() );
        Assert.Equal( 2, response.RootElement.GetProperty( "id" ).GetInt32() );
        Assert.Equal( "Čitanje", response.RootElement.GetProperty( "result" ).GetProperty( "content" )[ 0 ].GetProperty( "text" ).GetString() );
        await desktop.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>( () => server.WaitAsync( ct ) );
        Assert.Equal( 0, await bridge.WaitAsync( ct ) );
    }

    [ Trait( "Category", "WindowsAcceptance" ) ]
    [ AvaloniaFact( DisplayName = "A second window cannot take over a waiting assistant endpoint and canceling frees it" ) ]
    public async Task OnlyOneWindowOwnsEndpoint()
    {
        using var limit = PipeDeadline();
        var ct = limit.Token;
        using var waiting = CancellationTokenSource.CreateLinkedTokenSource( ct );
        var name = PipeName();
        var server = AssistantMcpTransport.ServeAsync( name, TestAssistantReadAsync, waiting.Token );
        var error = await Record.ExceptionAsync( () => AssistantMcpTransport.ServeAsync( name, TestAssistantReadAsync, ct ) );
        Assert.True( error is IOException or UnauthorizedAccessException, error?.ToString() );
        await waiting.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>( () => server.WaitAsync( ct ) );
        var next = AssistantMcpTransport.ServeAsync( name, TestAssistantReadAsync, ct );
        using ( NamedPipeClientStream client = new( ".", name, PipeDirection.InOut, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly ) )
        {
            await client.ConnectAsync( ct );
        }
        await next.WaitAsync( ct );
    }

    [ Trait( "Category", "WindowsAcceptance" ) ]
    [ AvaloniaFact( DisplayName = "With no desktop listener the command exits unsuccessfully without writing diagnostic text to MCP stdout" ) ]
    public async Task OfflineDesktopRefusesBridge()
    {
        using var limit = PipeDeadline();
        using MemoryStream output = new();
        Assert.Equal( 1, await AssistantMcpTransport.BridgeAsync( PipeName(), Stream.Null, output, limit.Token ) );
        Assert.Equal( 0, output.Length );
    }

    private static Task<string?> TestAssistantReadAsync( string client, AssistantRead command, CancellationToken token )
    {
        token.ThrowIfCancellationRequested();
        Assert.Equal( "Test reader", client );
        Assert.Equal( AssistantRead.BookTitle, command );
        return Task.FromResult<string?>( "Čitanje" );
    }

    private static string PipeName() => "BP" + Guid.NewGuid().ToString( "N" )[ .. 16 ];

    private static CancellationTokenSource PipeDeadline()
    {
        var limit = CancellationTokenSource.CreateLinkedTokenSource( TestContext.Current.CancellationToken );
        limit.CancelAfter( TimeSpan.FromSeconds( 15 ) );
        return limit;
    }
}
