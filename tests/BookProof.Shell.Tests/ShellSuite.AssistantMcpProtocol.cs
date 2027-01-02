using System.Text;
using System.Text.Json;
using Avalonia.Headless.XUnit;
using Xunit;

namespace Vipl.BookProof.Shell.Tests;

public sealed partial class ShellSuite
{
    private const string McpInitialize = """{"jsonrpc":"2.0","id":"start","method":"initialize","params":{"protocolVersion":"2025-06-18","clientInfo":{"name":"Читач","version":"1"},"capabilities":{}}}""";
    private const string McpReady = """{"jsonrpc":"2.0","method":"notifications/initialized"}""";
    private const string McpTitle = """{"jsonrpc":"2.0","id":5,"method":"tools/call","params":{"name":"bookproof_book_title","arguments":{}}}""";
    private const string McpCount = """{"jsonrpc":"2.0","id":6,"method":"tools/call","params":{"name":"bookproof_document_count"}}""";
    private const string McpPing = """{"jsonrpc":"2.0","id":7,"method":"ping"}""";

    // #725. A real privacy decision for one field cannot authorize another, even in the same local session.
    [ AvaloniaFact( DisplayName = "MCP advertises only the two read tools and applies book permissions on every call" ) ]
    public async Task McpBookPermissions()
    {
        const string list = """{"jsonrpc":"2.0","id":4,"method":"tools/list"}""";
        const string title = "Пример \"A\"\nB";
        using var scope = AssistantView( await AssistantBookAsync( title ), out _, out var access );
        using var input = McpInput( [ McpInitialize, McpReady, list, McpTitle, McpCount, McpTitle.Replace( "5", "8", StringComparison.Ordinal ), McpPing ] );
        using MemoryStream output = new();
        List<AssistantReadRequest> prompts = [];
        await access.ListenAsync( () => Task.FromResult( true ),
            ( read, token ) =>
        {
            Assert.True( access.Listening );
            access.SetOverride( AssistantRead.BookTitle, AssistantPermission.Allow );
            return AssistantMcpProtocol.RunAsync( input, output, read, token );
        },
            request =>
        {
            prompts.Add( request );
            return Task.FromResult( prompts.Count <= 2 );
        } );

        Assert.False( access.Listening );
        Assert.Equal( [ AssistantRead.BookTitle, AssistantRead.DocumentCount, AssistantRead.BookTitle ], prompts.Select( prompt => prompt.Command ) );
        Assert.All( prompts, prompt =>
        {
            Assert.Equal( "Читач", prompt.Endpoint.Actor );
            Assert.Equal( "mcp+stdio://localhost/", prompt.Endpoint.Destination.AbsoluteUri );
        } );
        var replies = McpResponses( output );
        Assert.Equal( "start", replies[ 0 ].GetProperty( "id" ).GetString() );
        Assert.Equal( "2025-06-18", replies[ 0 ].GetProperty( "result" ).GetProperty( "protocolVersion" ).GetString() );
        var tools = replies[ 1 ].GetProperty( "result" ).GetProperty( "tools" ).EnumerateArray().ToArray();
        Assert.Equal( [ "bookproof_book_title", "bookproof_document_count" ], tools.Select( tool => tool.GetProperty( "name" ).GetString() ) );
        Assert.All( tools,
            tool =>
        {
            Assert.True( tool.GetProperty( "annotations" ).GetProperty( "readOnlyHint" ).GetBoolean() );
            Assert.False( tool.GetProperty( "inputSchema" ).GetProperty( "additionalProperties" ).GetBoolean() );
        } );
        Assert.Equal( [ 4, 5, 6, 8, 7 ], replies.Skip( 1 ).Select( reply => reply.GetProperty( "id" ).GetInt32() ) );
        Assert.Equal( title, TextResult( replies[ 2 ] ) );
        Assert.Equal( "1", TextResult( replies[ 3 ] ) );
        Assert.True( replies[ 4 ].GetProperty( "result" ).GetProperty( "isError" ).GetBoolean() );
        Assert.Equal( "Access denied", TextResult( replies[ 4 ] ) );
        Assert.Equal( [ true, true, false ], access.Activity.Select( activity => activity.Granted ) );
        return;

        static string? TextResult( JsonElement reply ) => reply.GetProperty( "result" ).GetProperty( "content" )[ 0 ].GetProperty( "text" ).GetString();
    }

    // #725. Neither a refused connection nor a stale consent dialog can start a reader or a permission prompt.
    [ AvaloniaTheory( DisplayName = "Local MCP waits for current connection consent before serving any input" ) ]
    [ InlineData( true ), InlineData( false ) ]
    public async Task McpConnectionConsent( bool stale )
    {
        using var scope = AssistantView( await BookAsync(), out _, out var access );
        TaskCompletionSource<bool> consent = new( TaskCreationOptions.RunContinuationsAsynchronously );
        var listen = access.ListenAsync( () => consent.Task,
            ( _, _ ) => throw new Xunit.Sdk.XunitException( "Unapproved connection opened" ),
            _ => throw new Xunit.Sdk.XunitException( "Unapproved connection prompted for data" ) );
        Assert.False( access.Listening );
        if ( stale )
        {
            access.Hidden = true;
            access.Hidden = false;
        }
        consent.SetResult( stale );
        await listen;
        Assert.False( access.Listening );
        Assert.Empty( access.Activity );
    }

    // #725. A blocked field gets no prompt. Disconnecting during a different request invalidates its answer.
    [ AvaloniaFact( DisplayName = "Book restrictions and disconnection prevent local MCP disclosure" ) ]
    public async Task McpDisconnectDuringRead()
    {
        using var scope = AssistantView( await AssistantBookAsync( "private" ), out _, out var access );
        await access.EditPrivacyAsync( () => Task.FromResult<AssistantPrivacySettings?>( new( false, AssistantLimit.Block ) ) );
        using var input = McpInput( [ McpInitialize, McpReady, McpTitle, McpCount, McpPing ] );
        using MemoryStream output = new();
        await access.ListenAsync( () => Task.FromResult( true ),
            ( read, token ) => AssistantMcpProtocol.RunAsync( input, output, read, token ),
            request =>
            {
                Assert.Equal( AssistantRead.DocumentCount, request.Command );
                access.Disconnect();
                return Task.FromResult( true );
            } );
        Assert.False( access.Listening );
        var denied = Assert.Single( access.Activity );
        Assert.Equal( AssistantRead.BookTitle, denied.Request.Command );
        Assert.False( denied.Granted );
        var answer = Assert.Single( McpResponses( output ).Skip( 1 ) );
        Assert.Equal( 5, answer.GetProperty( "id" ).GetInt32() );
        Assert.True( answer.GetProperty( "result" ).GetProperty( "isError" ).GetBoolean() );
    }

    // #725. A spoofed label must never enter the consent UI, even if the peer follows up with valid tool calls.
    [ Theory( DisplayName = "MCP refuses control characters, bidi overrides, blank and overlong client labels" ) ]
    [ InlineData( @"line\nbreak" ), InlineData( @"ab\u202ecd" ), InlineData( @"\u2067" ), InlineData( "  " ), InlineData( null ) ]
    public async Task McpRejectsUnsafeClient( string? name )
    {
        var initialize = McpInitialize.Replace( "Читач", name ?? new string( 'a', 81 ), StringComparison.Ordinal );
        var replies = await McpRepliesAsync( UnexpectedMcpRead, initialize, McpReady, McpTitle );
        Assert.Equal( [ - 32602, - 32002 ], replies.Select( McpErrorCode ) );
    }

    // #725. Fragmentation, invalid JSON and oversized input must never smuggle a second command into a read.
    [ Fact( DisplayName = "MCP skips malformed frames and refuses premature, repeated, unknown and parameterized requests" ) ]
    public async Task McpRejectsUntrustedFrames()
    {
        var large = new string( ' ', 70_000 ) + McpTitle;
        var unknown = McpTitle.Replace( "bookproof_book_title", "bookproof_export", StringComparison.Ordinal );
        var arguments = McpTitle.Replace( "{}", """{"path":"other.epub"}""", StringComparison.Ordinal );
        var duplicate = McpTitle.Replace( "{}", """{"x":1,"x":2}""", StringComparison.Ordinal );
        var notification = McpTitle.Replace( "\"id\":5,", "", StringComparison.Ordinal );
        var replies = await McpRepliesAsync( UnexpectedMcpRead, "{", McpInitialize, McpTitle, McpReady, McpInitialize, notification,
            unknown, arguments, duplicate, large, McpPing );
        Assert.Equal( [ - 32700, - 32002, - 32600, - 32602, - 32602, - 32700, - 32600 ],
            replies.Where( reply => reply.TryGetProperty( "error", out _ ) ).Select( McpErrorCode ) );
        Assert.Equal( 7, replies[ ^ 1 ].GetProperty( "id" ).GetInt32() );
        Assert.Equal( 0, replies[ ^ 1 ].GetProperty( "result" ).GetPropertyCount() );
    }

    // #725. Closing a connection while consent is pending must not publish a late answer or process a queued request.
    [ Fact( DisplayName = "Cancelling the host suppresses the answer and stops the MCP session" ) ]
    public async Task McpCancellation()
    {
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource( TestContext.Current.CancellationToken );
        using var input = McpInput( [ McpInitialize, McpReady, McpTitle, McpCount ] );
        using MemoryStream output = new();
        var calls = 0;
        await Assert.ThrowsAnyAsync<OperationCanceledException>( () => AssistantMcpProtocol.RunAsync( input,
            output,
            ( _, _, token ) =>
        {
            Assert.Equal( cancellation.Token, token );
            calls ++;
            cancellation.Cancel();
            return Task.FromResult<string?>( "private" );
        },
            cancellation.Token ) );
        Assert.Equal( 1, calls );
        Assert.Equal( "start", Assert.Single( McpResponses( output ) ).GetProperty( "id" ).GetString() );
    }

    private static Task<string?> UnexpectedMcpRead( string client, AssistantRead command, CancellationToken ct ) =>
        throw new Xunit.Sdk.XunitException( "The MCP request must not reach the host" );

    private static int McpErrorCode( JsonElement reply ) => reply.GetProperty( "error" ).GetProperty( "code" ).GetInt32();

    private static async Task<JsonElement[]> McpRepliesAsync( Func<string, AssistantRead, CancellationToken, Task<string?>> read, params string[] frames )
    {
        using var input = McpInput( frames );
        using MemoryStream output = new();
        await AssistantMcpProtocol.RunAsync( input, output, read, TestContext.Current.CancellationToken );
        return McpResponses( output );
    }

    private static MemoryStream McpInput( string[] frames ) => new FragmentedMcpInput( Encoding.UTF8.GetBytes( string.Join( "\r\n", frames ) + "\r\n" ) );

    private static JsonElement[] McpResponses( MemoryStream output ) => [ .. Encoding.UTF8.GetString( output.ToArray() )
        .Split( '\n', StringSplitOptions.RemoveEmptyEntries )
        .Select( line => JsonElement.Parse( line ) ) ];

    private sealed class FragmentedMcpInput( byte[] bytes ) : MemoryStream( bytes )
    {
        public override ValueTask<int> ReadAsync( Memory<byte> buffer, CancellationToken cancellationToken = default ) =>
            base.ReadAsync( buffer[ .. Math.Min( 37, buffer.Length ) ], cancellationToken );
    }
}
