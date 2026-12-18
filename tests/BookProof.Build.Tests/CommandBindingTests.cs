using System.Text.Json;
using Vipl.BookProof.CodeMetrics;
using Xunit;

namespace Vipl.BookProof.Build.Tests;

public sealed class CommandBindingTests
{
    private static readonly JsonElement Expected = JsonElement.Parse( File.ReadAllBytes( Path.Combine( Repository.Root, "tests/BookProof.Build.Tests/CommandBindings.json" ) ) );

    public static TheoryData<string> Files => new( Expected.EnumerateObject().Select( item => item.Name ) );

    // #471, #632, #646. Preserve each startup link and exact registration separately, even in files with multiple routers.
    [ Theory, MemberData( nameof( Files ) ) ]
    public void RegistrationUsesItsOwnRouterAndSource( string file )
    {
        var source = File.ReadAllText( Path.Combine( Repository.Root, file ) );
        var actual = CommandBindings.Registrations( source ).Order( StringComparer.Ordinal );
        var expected = Expected.GetProperty( file ).EnumerateArray().Select( value => value.GetString()! );
        Assert.Equal( expected, actual );
    }

    // #638 and #471. An open prefix, an unrelated receiver or an incomplete iteration used to give false evidence.
    [ Theory ]
    [ InlineData( "other.Register( command.Id, Run );" ) ]
    [ InlineData( "router.RegisterPrefix( command.Id, Run );" ) ]
    [ InlineData( "router.Register( command.Title, Run );" ) ]
    [ InlineData( "/* router.Register( command.Id, Run ); */" ) ]
    [ InlineData( "Log( \"router.Register( command.Id, Run );\" );" ) ]
    public void ALookalikeDoesNotProveRegistration( string body )
    {
        const string bind = "router.Register( command.Id, Run );";
        var expected = Assert.Single( CommandBindings.Registrations( Host( bind ) ) );
        Assert.DoesNotContain( expected, CommandBindings.Registrations( Host( body ) ) );
        Assert.DoesNotContain( expected, CommandBindings.Registrations( Host( bind, "Commands.Skip(1)" ) ) );
        return;

        static string Host( string code, string table = "Commands" ) =>
            $"class Host {{ void Install() {{ foreach (var command in {table}) {{ {code} }} }} }}";
    }
}
