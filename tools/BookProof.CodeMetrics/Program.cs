using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Xml;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Text;
using Vipl.BookProof.CodeMetrics;

switch ( args.FirstOrDefault() )
{
    case "compare-trx":
        return TestComparison.Run( args[ 1 .. ] );
    case "clones":
        return CloneCheck.Run( args[ 1 .. ] );
    case "move-catalog":
        return CatalogMove.Run( args[ 1 .. ] );
    case "command-matrix":
        return CommandMatrix.Run( args[ 1 .. ] );
}

var report = args.FirstOrDefault() == "report";

var options = args.Skip( report ? 1 : 0 ).Chunk( 2 ).ToDictionary( pair => pair[ 0 ], pair => pair[ 1 ] );

var root = Path.GetFullPath( options.GetValueOrDefault( "--root", "." ) );

var limit = int.Parse( options.GetValueOrDefault( "--line-limit", "40" ), System.Globalization.CultureInfo.InvariantCulture );

if ( limit < 1 )
{
    throw new ArgumentOutOfRangeException( nameof( args ), limit, "--line-limit must be at least 1." );
}

var before = Measure( options[ "--baseline" ] );

var after = Measure( null );

if ( report )
{
    var comparison = before.ToDictionary( pair => pair.Key, pair => new Comparison( pair.Value, after[ pair.Key ] ) );
    Console.WriteLine( JsonSerializer.Serialize( comparison, MeasurementJson.Default.DictionaryStringComparison ) );
}
else
{
    Console.WriteLine( JsonSerializer.Serialize( new Measurement( before, after ), MeasurementJson.Default.Measurement ) );
}

return 0;

Dictionary<string, Summary> Measure( string? revision )
{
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
    if ( report )
    {
        groups.Add( "documentation", [] );
    }
    var totals = groups.Keys.ToDictionary( name => name, _ => new TextTotals() );
    foreach ( var ( path, data ) in SourceFiles.Read( root, revision, report ) )
    {
        var group = path.Split( '/' )[ 0 ] switch
        {
            "src" => "application",
            "docs" => "documentation",
            _ => "tests"
        };
        var extension = Path.GetExtension( path );
        var text = Encoding.UTF8.GetString( data );
        totals[ group ].Add( text, data.Length );
        if ( extension is ".cs" or ".axaml" or ".resx" or ".json" )
        {
            groups[ group ].Add( Count( text.TrimStart( '\uFEFF' ), extension ) );
        }
    }
    return groups.ToDictionary( pair => pair.Key, pair => Summarize( pair.Value, totals[ pair.Key ] ) );
}

Summary Summarize( List<FileMetrics> files, TextTotals totals )
{
    var lines = files.Where( file => file.Extension is ".cs" or ".axaml" ).SelectMany( file => file.Lines ).Where( count => count > 0 ).Order().ToArray();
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
        limit,
        totals.Files,
        totals.Bytes,
        totals.NonblankLines,
        totals.NonwhitespaceCharacters );

    int Tokens( string extension ) => files.Where( file => file.Extension == extension ).Sum( file => file.Lines.Sum() );
}

static FileMetrics Count( string text, string extension )
{
    var source = SourceText.From( text );
    var counts = new int[ source.Lines.Count ];
    switch ( extension )
    {
        case ".cs":
            CountCode( source, Add );
            break;
        case ".json":
            CountJson( text, Add );
            break;
        default:
            CountMarkup( text, source, Add );
            break;
    }
    return new( extension, counts );

    void Add( int position ) => counts[ source.Lines.GetLineFromPosition( position ).LineNumber ] ++;
}

static void CountCode( SourceText source, Action<int> add )
{
    var tree = CSharpSyntaxTree.ParseText( source, new CSharpParseOptions( LanguageVersion.Preview ) );
    foreach ( var token in tree.GetRoot().DescendantTokens().Where( token => token is { IsMissing: false, Span.Length: > 0 } ) )
    {
        add( token.SpanStart );
    }
}

static void CountJson( string text, Action<int> add )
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
                add( Encoding.UTF8.GetCharCount( bytes.AsSpan( 0, position ) ) );
            }
        }
        add( Encoding.UTF8.GetCharCount( bytes.AsSpan( 0, start ) ) );
        consumed = checked( ( int ) json.BytesConsumed );
        if ( json.TokenType == JsonTokenType.PropertyName )
        {
            add( Encoding.UTF8.GetCharCount( bytes.AsSpan( 0, consumed - 1 ) ) );
        }
    }
}

static void CountMarkup( string text, SourceText source, Action<int> add )
{
    using var reader = XmlReader.Create( new StringReader( text ), new XmlReaderSettings
    {
        DtdProcessing = DtdProcessing.Ignore,
        XmlResolver = null
    } );
    while ( reader.Read() )
    {
        switch ( reader.NodeType )
        {
            case XmlNodeType.Element:
                CountTag();
                break;
            case XmlNodeType.EndElement:
                var name = Position();
                add( name - 2 );
                add( name );
                add( text.IndexOf( '>', name ) );
                break;
            case XmlNodeType.Text or XmlNodeType.CDATA when !string.IsNullOrWhiteSpace( reader.Value ):
                add( Position() );
                break;
        }
    }
    return;

    int Position()
    {
        var info = ( IXmlLineInfo ) reader;
        return source.Lines[ info.LineNumber - 1 ].Start + info.LinePosition - 1;
    }

    void CountTag()
    {
        var name = Position();
        add( name - 1 );
        add( name );
        var end = TagEnd( text, name );
        add( reader.IsEmptyElement ? end - 1 : end );
        for ( var index = 0; index < reader.AttributeCount; index ++ )
        {
            reader.MoveToAttribute( index );
            var attribute = Position();
            add( attribute );
            var equals = text.IndexOf( '=', attribute + reader.Name.Length );
            add( equals );
            var value = equals + 1;
            while ( char.IsWhiteSpace( text[ value ] ) )
            {
                value ++;
            }

            add( value );
        }
        reader.MoveToElement();
    }
}

static int TagEnd( string text, int start )
{
    var quote = '\0';
    for ( var index = start; index < text.Length; index ++ )
    {
        var current = text[ index ];
        switch ( current )
        {
            case not '\0' when current == quote:
                quote = '\0';
                break;
            case '\'' or '"' when quote == '\0':
                quote = current;
                break;
            case '>' when quote == '\0':
                return index;
        }
    }
    throw new InvalidDataException( "Unterminated markup tag." );
}

internal sealed record FileMetrics( string Extension, int[] Lines );

internal sealed record Summary( int SyntaxFiles,
    int SyntaxTokens,
    int CsharpTokens,
    int MarkupTokens,
    int ResourceTokens,
    int ConfigurationTokens,
    int CodeLines,
    int P95TokensPerLine,
    int MaxTokensPerLine,
    int LinesAboveLimit,
    int LineLimit,
    int Files,
    long Bytes,
    long NonblankLines,
    long NonwhitespaceCharacters );

internal sealed record Comparison( Summary Before, Summary After )
{
    public double? TokenReductionPercent => Reduction( Before.SyntaxTokens, After.SyntaxTokens );

    public double? ByteReductionPercent => Reduction( Before.Bytes, After.Bytes );

    private static double? Reduction( long before, long after ) =>
        before == 0 ? null : Math.Round( 100 * ( 1 - ( double ) after / before ), 2 );
}

internal sealed record Measurement( Dictionary<string, Summary> Before, Dictionary<string, Summary> After );

[ JsonSourceGenerationOptions( PropertyNamingPolicy = JsonKnownNamingPolicy.SnakeCaseLower, WriteIndented = true ) ]
[ JsonSerializable( typeof( Measurement ) ) ]
[ JsonSerializable( typeof( Dictionary<string, Comparison> ) ) ]
internal sealed partial class MeasurementJson : JsonSerializerContext;
