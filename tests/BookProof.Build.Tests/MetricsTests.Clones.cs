using System.Text.Json;
using Xunit;

namespace Vipl.BookProof.Build.Tests;

public sealed partial class MetricsTests
{
    private const string Copy = """
        internal static int Total(IReadOnlyList<Order> orders, decimal threshold)
        {
            var total = 0;
            foreach (var order in orders)
            {
                if (order.Amount > threshold && order.Customer is { Active: true } customer)
                {
                    total += customer.Discount(order.Amount, "standard");
                }
            }
            return total;
        }
        """;

    private void Sample( string name, string body = Copy, string scope = "src" ) =>
        Write( $"class {name} {{\n{body}\n}}", $"{scope}/{name}.cs" );

    private Task<string> Clones( int exit, params string[] flags ) =>
        Run( exit, "dotnet", [ Tool, "clones", .. flags ] );

    private JsonElement Entries( string prefix = "" ) =>
        JsonElement.Parse( File.ReadAllText( Path.Combine( _root.FullName, "scripts", prefix + "clone-allowlist.json" ) ) );

    // #667. The old CI gate requires explicit approval for source and records every reduction.
    [ Fact ]
    public async Task SourceListTracksCopiesAndShrinkage()
    {
        Sample( "First" );
        Sample( "Second", Copy.Replace( "standard", "premium" ) );
        var output = await Clones( 1, "--write" );
        Assert.Contains( "src/First.cs", output );
        Assert.Contains( "src/Second.cs", output );
        await Clones( 0, "--write", "--accept-new" );
        await Clones( 0 );
        var recorded = Entries()[ 0 ].GetProperty( "tokens" ).GetInt32();
        Sample( "Second", Copy.Replace( "return total;", "return total * 2;" ) );
        Assert.DoesNotContain( "New duplicated block", await Clones( 1 ) );
        await Clones( 0, "--write" );
        Assert.True( Entries()[ 0 ].GetProperty( "tokens" ).GetInt32() < recorded );
        Sample( "Second", "" );
        await Clones( 1 );
        await Clones( 0, "--write" );
        Assert.Empty( Entries().EnumerateArray() );
    }

    // #667. Test debt cannot grow even with source approval, or borrow a source entry.
    [ Fact ]
    public async Task TestListOnlyShrinks()
    {
        Sample( "First" );
        Sample( "Second", scope: "tests" );
        await Clones( 0 );
        Sample( "First", scope: "tests" );
        Sample( "Second" );
        await Clones( 1, "--write", "--accept-new" );
        Assert.Empty( Entries( "test-" ).EnumerateArray() );
        var seed = Entries().GetRawText().Replace( "src/", "tests/" );
        Write( seed, "scripts/clone-allowlist.json" );
        await Clones( 1 );
        Write( seed, "scripts/test-clone-allowlist.json" );
        await Clones( 0, "--write", "--accept-new" );
        Sample( "Second", Copy.Replace( "return total;", "return total * 2;" ), "tests" );
        await Clones( 1 );
        await Clones( 0, "--write" );
        Sample( "Third", Copy.Replace( "return total;", "return total - 3;" ), "tests" );
        await Clones( 1, "--write", "--accept-new" );
        Assert.Equal( 2, Entries( "test-" ).GetArrayLength() );
    }

    // #667. A third identical occurrence in one file cannot consume an exception twice.
    [ Fact ]
    public async Task PreservesOnlyApprovedOccurrences()
    {
        const string pair = $"class A {{ {Copy} }} struct B {{ {Copy} }}";
        Write( pair );
        await Clones( 0, "--write", "--accept-new" );
        Write( pair + $" interface C {{ {Copy} }}" );
        await Clones( 1, "--write" );
        Assert.Equal( 2, Entries().GetArrayLength() );
        await Clones( 1 );
    }

    // #667. The compiler recognizes literal boundaries and preserves disabled editions and using declarations.
    [ Fact ]
    public async Task NormalizesLiteralsAndKeepsUsingDeclarations()
    {
        const string code = """"
            using Alias = System.Collections.Generic.List<int>;
            #if OTHER_EDITION
            // comment
            using var stream = Open();
            var text = $"{ ( flag ? "a" : "b" ) } {value:N0}" + @"say ""hi""" + """raw""" + '\'' + 'x';
            """";
        foreach ( var name in new[] { "A", "B" } )
        {
            Write( $"{code}\n{Copy}\n#endif", $"src/{name}.cs" );
        }
        var output = await Clones( 1, "--details" );
        Assert.Contains( "src/A.cs:4-", output );
        Assert.Contains( "using var stream = Open ( ) ; var text = L + L + L + L + L ;", output );
        Assert.DoesNotContain( "Alias", output );
    }

    // #667. Repetitive data and differently named operations do not establish a clone.
    [ Fact ]
    public async Task IgnoresUniformListsAndRenamedCode()
    {
        var data = "int[] Values = [" + string.Join( ",", Enumerable.Range( 1, 90 ) ) + "];";
        Sample( "A", data + Copy );
        Sample( "B", Copy.Replace( "order", "line" ) + data );
        await Clones( 0 );
    }
}
