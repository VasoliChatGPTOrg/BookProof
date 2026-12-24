using Xunit;

namespace Vipl.BookProof.Build.Tests;

public sealed partial class MetricsTests
{
    private async Task<string> FormatSampleAsync( string source, bool preserveTokens = false )
    {
        File.Copy( Path.Combine( Repository.Root, ".editorconfig" ), Path.Combine( _root.FullName, ".editorconfig" ) );
        var path = Write( source );
        if ( preserveTokens )
        {
            await Baseline();
        }
        await Run( 1, "dotnet", StyleTool, "--root", _root.FullName, "--check" );
        await Run( 0, "dotnet", StyleTool, "--root", _root.FullName, "--write" );
        await Run( 0, "dotnet", StyleTool, "--root", _root.FullName, "--check" );
        var formatted = ( await File.ReadAllTextAsync( path, TestContext.Current.CancellationToken ) ).ReplaceLineEndings( "\n" );
        if ( !preserveTokens )
            return formatted;

        var ( before, after ) = await Application();
        Assert.Equal( Number( before ), Number( after ) );
        return formatted;
    }

    // #670. Preserve the formatter's original brace and increment rules.
    [ Fact ]
    public async Task FormatsControlFlow()
    {
        var text = await FormatSampleAsync( "class Sample{int Counter;int Read()=>Counter;void Work(){if(Counter>0)Counter++;if(Counter==0)return;}}" );
        Assert.Contains( "Read() => Counter", text );
        Assert.Contains( "Counter ++;", text );
        Assert.Matches( @"if \( Counter > 0 \)\s*\{", text );
        Assert.Matches( @"if \( Counter == 0 \)\s*return;", text );
    }

    // #670. Only long query chains wrap their operations.
    [ Fact ]
    public async Task WrapsQueries()
    {
        var text = await FormatSampleAsync( "class Sample{void Read(){var groups=documents.SelectMany(d=>GetBlocks(d.Book))."
            + "SelectMany(e=>e.Classes.Select(token=>(Token:token,Tag:e.Name)))."
            + "GroupBy(x=>x.Token,StringComparer.Ordinal).OrderBy(g=>g.Key,StringComparer.Ordinal);"
            + "var shortQuery=documents.Where(d=>d.Ready).Select(d=>d.Name).ToArray();}}" );
        foreach ( var step in new[] { "SelectMany", "GroupBy", "OrderBy" } )
        {
            Assert.Contains( $"\n            .{step}(", text );
        }
        Assert.Contains( "var shortQuery = documents.Where( d => d.Ready ).Select( d => d.Name ).ToArray();", text );
    }

    // #670. Literal syntax and markup content survive formatting unchanged.
    [ Fact ]
    public async Task PreservesLiterals()
    {
        var markup = Write( "<Panel><Caption>Literal text</Caption></Panel>", "src/Sample.axaml" );
        var text = await FormatSampleAsync( """class Sample{string Value="a+(b)=>c:[]{}";}""" );
        Assert.Contains( "\"a+(b)=>c:[]{}\"", text );
        Assert.Contains( "<Caption>Literal text</Caption>", await File.ReadAllTextAsync( markup, TestContext.Current.CancellationToken ) );
    }

    // #670. Multiline child collections align their braces with the member.
    [ Fact ]
    public async Task AlignsNestedMembers()
    {
        var text = await FormatSampleAsync( """class Sample{void Build(){Add(new Box{Template=new Template((item,_)=>{var row=new Row{Caption="Title",Children={new Text{Value="Caption"}}};Place(row,new Text{Value="Shortcut",Classes={"muted"}},0,1);return row;})});}}""" );
        var lines = text.Split( '\n' );
        for ( var index = 0; index < lines.Length - 1; index ++ )
        {
            if ( lines[ index ].Trim() is "Children =" or "Classes =" )
            {
                Assert.Equal( Indent( lines[ index ] ), Indent( lines[ index + 1 ] ) );
            }
        }
        return;
        static int Indent( string value ) => value.Length - value.TrimStart().Length;
    }

    // #670. Array and collection expressions retain the owning initializer's indentation.
    [ Fact ]
    public async Task IndentsCollectionElements()
    {
        var elements = string.Join( ",", Enumerable.Range( 0, 16 ).Select( index => $"Names.Element{index}" ) );
        var text = await FormatSampleAsync( "class Sample{object First = new[]{" + elements + "};object[] Second = [" + elements + "];}", true );
        var lines = text.Split( '\n' ).Where( line => line.Contains( "Names.Element" ) ).ToArray();
        Assert.True( lines.Length > 16 );
        Assert.All( lines[ 1 .. 16 ].Concat( lines[ 17 .. ] ), line => Assert.StartsWith( "        Names.Element", line ) );
    }

    // #670. Auto-properties stay inline while pointer arrows and lambda arrows follow different spacing rules.
    [ Fact ]
    public async Task SeparatesArrows()
    {
        var text = await FormatSampleAsync( """
            class Sample {
            public object Value
            {
            get; private set;
            } = new( );
            public int[] Values {get;set;} = [ ];
            bool Ready(bool value)=>! value;
            System.Func<int,int> Increment = value=>value+1;
            unsafe void Visit(Node* node){node ->Read( );}
            int Custom {get {return 1;} set {Work(value);}}
            int Commented {
            // Preserve this accessor comment.
            get; set;
            }
            }
            """ );
        Assert.Contains( "public object Value { get; private set; } = new();", text );
        Assert.Contains( "public int[] Values { get; set; } = [];", text );
        Assert.Contains( "Ready( bool value ) => !value", text );
        Assert.Contains( "value => value + 1", text );
        Assert.Contains( "node->Read();", text );
        Assert.Matches( @"get\s*\n\s*\{\s*return 1;", text );
        Assert.Contains( "// Preserve this accessor comment.", text );
    }

    // #670. Ternary spacing must preserve namespace separators and named arguments.
    [ Fact ]
    public async Task SpacesConditionals()
    {
        var text = await FormatSampleAsync( """
            class Sample:Base {
            global::System.String Caption(bool original,bool invalid)=>original?invalid?"Read-only · Invalid source":"Read-only":"Editable";
            void Call(){Run(name: "value");}
            string Literal = "line:column";
            }
            """, true );
        Assert.Contains( "original ? invalid ? \"Read-only · Invalid source\" : \"Read-only\" : \"Editable\"", text );
        Assert.Contains( "global::System.String", text );
        Assert.Contains( "class Sample : Base", text );
        Assert.Contains( "Run( name: \"value\" )", text );
        Assert.Contains( "\"line:column\"", text );
    }

    // #670. Compact collections must preserve comments and control bodies.
    [ Fact ]
    public async Task PreservesCollectionComments()
    {
        var text = await FormatSampleAsync( """
            class Sample {
            List<int> Lines = new List<int>
            {
            0
            };
            int[] Values = new int[] {0,1,2,3};
            List<int> Larger = new() {0,1,2,3,4};
            List<int> Explained = new() {
            // Preserve this element comment.
            0
            };
            void Work(){if(true){Call();}}
            }
            """, true );
        Assert.Contains( "new List<int> { 0 };", text );
        Assert.Contains( "new int[] { 0, 1, 2, 3 };", text );
        Assert.Matches( @"Larger = new\(\)\s*\n\s*\{", text );
        Assert.Matches( @"if \( true \)\s*\n\s*\{\s*Call\(\);", text );
        Assert.Contains( "// Preserve this element comment.", text );
    }

    // #670. Custom accessors and methods need separation from adjacent members.
    [ Fact ]
    public async Task SeparatesMembers()
    {
        var text = await FormatSampleAsync( """
            class Sample {
            static object InkProperty;
            public object Ink {get=>GetValue(InkProperty);set=>SetValue(InkProperty,value);}
            public object Stored {get;set{field=value;}}
            public int Count {get;set;}
            public int Limit {get;set;}
            void Work(){Call();}
            void Finish(){Call();}
            }
            """, true );
        Assert.Matches( @"InkProperty;\n\n    public object Ink", text );
        Assert.Matches( @"get => GetValue\( InkProperty \);\n\s+set => SetValue\( InkProperty, value \);", text );
        Assert.Contains( "field = value;", text );
        Assert.Contains( "public int Count { get; set; }\n    public int Limit { get; set; }", text );
        Assert.Matches( @"\n    }\n\n    void Finish", text );
    }

    // #670. Wrapped arguments and parameters retain continuation indentation.
    [ Fact ]
    public async Task IndentsArguments()
    {
        var text = await FormatSampleAsync( """
            class Sample {
            void Work(
            int first,
            int second) {
            var result = Format(
            first,
            second);
            }
            }
            """, true );
        Assert.Contains( "void Work(\n        int first,\n        int second )", text );
        Assert.Contains( "var result = Format(\n            first,\n            second );", text );
    }
}
