using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Vipl.BookProof.Shell;

/// <summary>One local MCP session. The client label is untrusted display text, never proof of permission.</summary>
public static class AssistantMcpProtocol
{
    private const int FrameLimit = 64 * 1024;
    private const int NestingLimit = 16;
    private const int ClientNameLimit = 80;
    private const int RequestIdLimit = 128;
    private const string ProtocolVersion = "2025-11-25";
    private const string TitleTool = "bookproof_book_title";
    private const string CountTool = "bookproof_document_count";
    private static readonly UTF8Encoding Utf8 = new( false, true );

    /// <summary>The host owns both streams and authorizes each read against the current book.</summary>
    public static async Task RunAsync( Stream input, Stream output, Func<string, AssistantRead, CancellationToken, Task<string?>> read, CancellationToken cancellationToken )
    {
        ArgumentNullException.ThrowIfNull( input );
        ArgumentNullException.ThrowIfNull( output );
        ArgumentNullException.ThrowIfNull( read );
        Session session = new( read );
        var buffer = new byte[ FrameLimit + 1 ];
        var used = 0;
        var skipping = false;
        while ( true )
        {
            cancellationToken.ThrowIfCancellationRequested();
            var count = await input.ReadAsync( buffer.AsMemory( used ), cancellationToken ).ConfigureAwait( false );
            if ( count == 0 )
                return;

            var scan = used;
            used += count;
            var start = 0;
            while ( scan < used )
            {
                var end = Array.IndexOf( buffer, ( byte ) '\n', scan, used - scan );
                if ( end < 0 )
                    break;
                if ( !skipping )
                {
                    var response = await session.HandleAsync( buffer.AsMemory( start, end - start ), cancellationToken ).ConfigureAwait( false );
                    if ( response is not null )
                    {
                        await ReplyAsync( output, response, cancellationToken ).ConfigureAwait( false );
                    }
                }
                skipping = false;
                start = end + 1;
                scan = start;
            }

            if ( !skipping && used - start > FrameLimit )
            {
                await ReplyAsync( output, Error( null, - 32600, "Frame too large" ), cancellationToken ).ConfigureAwait( false );
                skipping = true;
            }
            used = skipping ? 0 : used - start;
            if ( used > 0 && start > 0 )
            {
                Buffer.BlockCopy( buffer, start, buffer, 0, used );
            }
        }
    }

    private static async Task ReplyAsync( Stream output, JsonObject response, CancellationToken ct )
    {
        ct.ThrowIfCancellationRequested();
        var json = response.ToJsonString();
        if ( Utf8.GetByteCount( json ) > FrameLimit )
        {
            json = Error( response[ "id" ]?.DeepClone(), - 32603, "Result too large" ).ToJsonString();
        }
        await output.WriteAsync( Utf8.GetBytes( json + "\n" ), ct ).ConfigureAwait( false );
        await output.FlushAsync( ct ).ConfigureAwait( false );
    }

    private sealed class Session( Func<string, AssistantRead, CancellationToken, Task<string?>> read )
    {
        private string? _client;
        private bool _ready;

        public async Task<JsonObject?> HandleAsync( ReadOnlyMemory<byte> frame, CancellationToken ct )
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                Utf8.GetCharCount( frame.Span );
                using var document = JsonDocument.Parse( frame, new JsonDocumentOptions
                {
                    AllowDuplicateProperties = false,
                    MaxDepth = NestingLimit
                } );
                var request = document.RootElement;
                if ( Text( request, "jsonrpc" ) != "2.0" || Text( request, "method" ) is not { Length: > 0 } method
                    || request.TryGetProperty( "result", out _ ) || request.TryGetProperty( "error", out _ ) )
                    return Error( null, - 32600, "Invalid request" );
                request.TryGetProperty( "params", out var parameters );
                if ( !request.TryGetProperty( "id", out var identity ) )
                {
                    if ( method == "notifications/initialized" && _client is not null && parameters.ValueKind is JsonValueKind.Object or JsonValueKind.Undefined )
                    {
                        _ready = true;
                    }
                    return null;
                }
                JsonNode? id = identity.ValueKind switch
                {
                    JsonValueKind.Number when identity.TryGetInt64( out var number ) => number,
                    JsonValueKind.String when identity.GetString() is { Length: <= RequestIdLimit } key => key,
                    _ => null
                };
                if ( id is null )
                    return Error( null, - 32600, "Invalid request" );
                if ( parameters.ValueKind is not ( JsonValueKind.Object or JsonValueKind.Undefined ) )
                    return InvalidParameters( id );
                return method switch
                {
                    "ping" => Result( id, new() ),
                    "initialize" when _client is null => Initialize( id, parameters ),
                    "initialize" => Error( id, - 32600, "Already initialized" ),
                    _ when !_ready => Error( id, - 32002, "Not initialized" ),
                    "tools/list" => Result( id, new()
                    {
                        [ "tools" ] = new JsonArray( Tool( TitleTool ), Tool( CountTool ) )
                    } ),
                    "tools/call" => await CallAsync( id, parameters, ct ).ConfigureAwait( false ),
                    _ => Error( id, - 32601, "Method not found" )
                };
            }
            catch ( Exception error ) when ( error is JsonException or DecoderFallbackException or InvalidOperationException )
            {
                return Error( null, - 32700, "Parse error" );
            }
        }

        private JsonObject Initialize( JsonNode id, JsonElement parameters )
        {
            if ( Text( parameters, "protocolVersion" ) is not { Length: > 0 } version
                || !parameters.TryGetProperty( "clientInfo", out var info )
                || Text( info, "name" ) is not { Length: > 0 and <= ClientNameLimit } name
                || string.IsNullOrWhiteSpace( name ) || name.Any( InvalidCharacter ) )
                return InvalidParameters( id );

            _client = name.Trim();
            return Result( id,
                new()
                {
                    [ "protocolVersion" ] = version is "2024-11-05" or "2025-03-26" or "2025-06-18" ? version : ProtocolVersion,
                    [ "capabilities" ] = new JsonObject
                    {
                        [ "tools" ] = new JsonObject()
                    },
                    [ "serverInfo" ] = new JsonObject
                    {
                        [ "name" ] = "BookProof",
                        [ "version" ] = "1.0"
                    }
                } );
        }

        private async Task<JsonObject> CallAsync( JsonNode id, JsonElement parameters, CancellationToken ct )
        {
            AssistantRead? command = Text( parameters, "name" ) switch
            {
                TitleTool => AssistantRead.BookTitle,
                CountTool => AssistantRead.DocumentCount,
                _ => null
            };
            if ( command is null || parameters.TryGetProperty( "arguments", out var arguments )
                && ( arguments.ValueKind != JsonValueKind.Object || arguments.GetPropertyCount() != 0 ) )
                return InvalidParameters( id );

            var value = await read( _client!, command.Value, ct ).WaitAsync( ct ).ConfigureAwait( false );
            ct.ThrowIfCancellationRequested();
            if ( value is { Length: > FrameLimit } )
                return Error( id, - 32603, "Result too large" );
            return Result( id, new()
            {
                [ "isError" ] = value is null,
                [ "content" ] = new JsonArray( new JsonObject
                {
                    [ "type" ] = "text",
                    [ "text" ] = value ?? "Access denied"
                } )
            } );
        }
    }

    private static bool InvalidCharacter( char value ) => char.GetUnicodeCategory( value ) is
        UnicodeCategory.Control or UnicodeCategory.Format or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator;

    private static string? Text( JsonElement source, string property ) =>
        source.ValueKind == JsonValueKind.Object && source.TryGetProperty( property, out var value ) && value.ValueKind == JsonValueKind.String
            ? value.GetString() : null;

    private static JsonObject Tool( string name ) => new()
    {
        [ "name" ] = name,
        [ "inputSchema" ] = new JsonObject
        {
            [ "type" ] = "object",
            [ "properties" ] = new JsonObject(),
            [ "additionalProperties" ] = false
        },
        [ "annotations" ] = new JsonObject
        {
            [ "readOnlyHint" ] = true,
            [ "openWorldHint" ] = false
        }
    };

    private static JsonObject InvalidParameters( JsonNode id ) => Error( id, - 32602, "Invalid params" );

    private static JsonObject Error( JsonNode? id, int code, string message ) => new()
    {
        [ "jsonrpc" ] = "2.0",
        [ "id" ] = id,
        [ "error" ] = new JsonObject
        {
            [ "code" ] = code,
            [ "message" ] = message
        }
    };

    private static JsonObject Result( JsonNode id, JsonObject result ) => new()
    {
        [ "jsonrpc" ] = "2.0",
        [ "id" ] = id,
        [ "result" ] = result
    };
}
