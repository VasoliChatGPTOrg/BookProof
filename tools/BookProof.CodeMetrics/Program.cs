using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Xml;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Text;
using Vipl.BookProof.CodeMetrics;

if ( args.FirstOrDefault() == "style" ) return await CodeStyle.RunAsync( args[ 1 .. ] );

var options = args.Chunk( 2 ).ToDictionary( pair => pair[ 0 ], pair => pair[ 1 ] );

var root = Path.GetFullPath( options[ "--root" ] );

var limit = int.Parse( options.GetValueOrDefault( "--line-limit", "40" ), System.Globalization.CultureInfo.InvariantCulture );

if ( limit < 1 )
{
    throw new ArgumentOutOfRangeException( nameof( args ), limit, "--line-limit must be at least 1." );
}

var before = Measure( options[ "--baseline" ] );

var after = Measure( null );

Console.WriteLine( JsonSerializer.Serialize( new Measurement( before, after ), MeasurementJson.Default.Measurement ) );

return 0;

Dictionary<string, Summary> Measure( string? revision )
{
    string[] measuredFolders = [ "src", "tests" ];
    var paths = revision is null
        ? measuredFolders
            .Where( folder => Directory.Exists( Path.Combine( root, folder ) ) )
            .SelectMany( folder => Directory.GetFiles( Path.Combine( root, folder ), "*", SearchOption.AllDirectories ) )
            .Select( path => Path.GetRelativePath( root, path ).Replace( '\\', '/' ) )
        : Git( "ls-tree", "-rz", "--name-only", revision, "--", "src", "tests" ).Split( '\0', StringSplitOptions.RemoveEmptyEntries );
    var groups = new Dictionary<string, List<FileMetrics>>
    {
        {
            "application",
            []
        },
        {
            "tests",
            []
        }
    };
    foreach ( var path in paths )
    {
        if ( path.Split( '/' ).Any( part => part is "Assets" or "bin" or "obj" or "__pycache__" ) )
            continue;
        var extension = Path.GetExtension( path );
        if ( extension != ".cs" && ( !path.StartsWith( "src/", StringComparison.Ordinal ) || extension is not ( ".axaml" or ".resx" or ".json" ) ) )
            continue;
        var text = ( revision is null ? File.ReadAllText( Path.Combine( root, path ) ) : Git( "show", revision + ":" + path ) ).TrimStart( '\uFEFF' );
        groups[ path.StartsWith( "src/", StringComparison.Ordinal ) ? "application" : "tests" ].Add( Count( text, extension ) );
    }
    return groups.ToDictionary( pair => pair.Key, pair => Summarize( pair.Value ) );
}

Summary Summarize( List<FileMetrics> files )
{
    var lines = files.Where( file => file.Extension is ".cs" or ".axaml" ).SelectMany( file => file.Lines ).Where( count => count > 0 ).Order().ToArray();
    int Tokens( string extension ) => files.Where( file => file.Extension == extension ).Sum( file => file.Lines.Sum() );
    var csharp = Tokens( ".cs" );
    var markup = Tokens( ".axaml" );
    var resources = Tokens( ".resx" );
    var configuration = Tokens( ".json" );
    return new( files.Count,
        csharp + markup + resources + configuration,
        csharp,
        markup,
        resources,
        configuration,
        lines.Length,
        lines.Length == 0 ? 0 : lines[ ( int ) Math.Ceiling( lines.Length * .95 ) - 1 ],
        lines.LastOrDefault(),
        lines.Count( count => count > limit ),
        limit );
}

static FileMetrics Count( string text, string extension )
{
    var source = SourceText.From( text );
    var counts = new int[ source.Lines.Count ];
    void Add( int position ) => counts[ source.Lines.GetLineFromPosition( position ).LineNumber ] ++;
    if ( extension == ".cs" )
    {
        var tree = CSharpSyntaxTree.ParseText( source, new CSharpParseOptions( LanguageVersion.Preview ) );
        foreach ( var token in tree.GetRoot().DescendantTokens() )
        {
            if ( !token.IsMissing && token.Span.Length > 0 )
            {
                Add( token.SpanStart );
            }
        }

        return new( extension, counts );
    }
    if ( extension == ".json" )
    {
        var bytes = Encoding.UTF8.GetBytes( text );
        var json = new Utf8JsonReader( bytes );
        var consumed = 0;
        while ( json.Read() )
        {
            var start = checked( ( int ) json.TokenStartIndex );
            for ( var position = consumed; position < start; position ++ )
            {
                if ( bytes[ position ] == ',' )
                {
                    Add( Encoding.UTF8.GetCharCount( bytes.AsSpan( 0, position ) ) );
                }
            }
            Add( Encoding.UTF8.GetCharCount( bytes.AsSpan( 0, start ) ) );
            consumed = checked( ( int ) json.BytesConsumed );
            if ( json.TokenType == JsonTokenType.PropertyName )
            {
                Add( Encoding.UTF8.GetCharCount( bytes.AsSpan( 0, consumed - 1 ) ) );
            }
        }
        return new( extension, counts );
    }
    using var reader = XmlReader.Create( new StringReader( text ), new XmlReaderSettings
    {
        DtdProcessing = DtdProcessing.Ignore,
        XmlResolver = null
    } );
    int Position()
    {
        var info = ( IXmlLineInfo ) reader;
        return source.Lines[ info.LineNumber - 1 ].Start + info.LinePosition - 1;
    }
    while ( reader.Read() )
    {
        if ( reader.NodeType == XmlNodeType.Element )
        {
            var name = Position();
            Add( name - 1 );
            Add( name );
            var end = TagEnd( text, name );
            Add( reader.IsEmptyElement ? end - 1 : end );
            for ( var index = 0; index < reader.AttributeCount; index ++ )
            {
                reader.MoveToAttribute( index );
                var attribute = Position();
                Add( attribute );
                var equals = text.IndexOf( '=', attribute + reader.Name.Length );
                Add( equals );
                var value = equals + 1;
                while ( char.IsWhiteSpace( text[ value ] ) )
                {
                    value ++;
                }

                Add( value );
            }
            reader.MoveToElement();
        }
        else if ( reader.NodeType == XmlNodeType.EndElement )
        {
            var name = Position();
            Add( name - 2 );
            Add( name );
            Add( text.IndexOf( '>', name ) );
        }
        else if ( reader.NodeType is XmlNodeType.Text or XmlNodeType.CDATA && !string.IsNullOrWhiteSpace( reader.Value ) )
        {
            Add( Position() );
        }
    }
    return new( extension, counts );
}

static int TagEnd( string text, int start )
{
    var quote = '\0';
    for ( var index = start; index < text.Length; index ++ )
    {
        var current = text[ index ];
        if ( quote != '\0' )
        {
            if ( current == quote )
            {
                quote = '\0';
            }
        }
        else if ( current is '\'' or '"' )
        {
            quote = current;
        }
        else if ( current == '>' )
            return index;
    }
    throw new InvalidDataException( "Unterminated markup tag." );
}

string Git( params string[] arguments )
{
    var start = new ProcessStartInfo( "git" )
    {
        WorkingDirectory = root,
        RedirectStandardOutput = true,
        RedirectStandardError = true,
        UseShellExecute = false
    };
    foreach ( var argument in arguments )
    {
        start.ArgumentList.Add( argument );
    }

    using var process = Process.Start( start ) ?? throw new InvalidOperationException( "Could not start Git." );
    var output = process.StandardOutput.ReadToEnd();
    var error = process.StandardError.ReadToEnd();
    process.WaitForExit();
    if ( process.ExitCode != 0 )
    {
        throw new InvalidOperationException( error );
    }

    return output;
}

sealed record FileMetrics( string Extension, int[] Lines );

sealed record Summary( int SyntaxFiles, int SyntaxTokens, int CsharpTokens, int MarkupTokens, int ResourceTokens, int ConfigurationTokens, int CodeLines,
    int P95TokensPerLine, int MaxTokensPerLine, int LinesAboveLimit, int LineLimit );

sealed record Measurement( Dictionary<string, Summary> Before, Dictionary<string, Summary> After );

[ JsonSourceGenerationOptions( PropertyNamingPolicy = JsonKnownNamingPolicy.SnakeCaseLower, WriteIndented = true ) ]
[ JsonSerializable( typeof( Measurement ) ) ]
sealed partial class MeasurementJson : JsonSerializerContext;
