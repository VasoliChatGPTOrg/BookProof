using Vipl.BookProof.Modules;
using Vipl.BookProof.Shell.Routing;
using Xunit;

namespace Vipl.BookProof.Shell.Tests;

public sealed partial class ShellSuite
{
    // #646 and #632: a catalog command without its feature may be disabled only when explicitly declared optional. An unrelated prefix
    // cannot supply that feature or satisfy verification for another required command. Moved here from GuiSuite.CommandMatrix (#667).
    [ Fact( DisplayName = "An optional command reports its absent feature and only its exact handler makes it available" ) ]
    public async Task RequiresExactHandler()
    {
        CommandDefinition required = new( "feature-required", "Required", "Fixture" );
        CommandDefinition optional = new( "feature-optional", "Optional", "Fixture", MissingHandlerReason: "Feature is absent" );
        CommandRouter router = new( () => null, () => [ required, optional ] );
        var prefixCalls = 0;
        router.RegisterPrefix( "feature-", _ =>
        {
            prefixCalls ++;
            return Task.CompletedTask;
        } );
        Assert.True( !router.HasHandler( required.Id ) && router.HasHandler( "feature-dynamic" ),
            "A prefix supplied a missing catalog handler or stopped resolving a dynamic command" );
        await router.ExecuteAsync( required.Id );
        Assert.Equal( 0, prefixCalls );
        var rejection = Assert.Throws<InvalidOperationException>( () => router.VerifyCatalog( [ optional.Id ] ) ).Message;
        Assert.Contains( required.Id, rejection, StringComparison.Ordinal );
        Assert.DoesNotContain( optional.Id, rejection, StringComparison.Ordinal );

        router.Register( required.Id, () => Task.CompletedTask );
        router.VerifyCatalog( [ optional.Id ] );
        Assert.Equal( optional.MissingHandlerReason, await router.ExecuteAsync( optional.Id ) );
        Assert.False( router.HasHandler( optional.Id ) );
        Assert.Equal( optional.MissingHandlerReason, router.Unavailable( optional.Id ) );
        Assert.Equal( optional.MissingHandlerReason, Assert.Single( router.Search( optional.Id, [] ) ).DisabledReason );
        Assert.Equal( 0, prefixCalls );

        var exactCalls = 0;
        router.Register( optional.Id, () => exactCalls ++ );
        router.VerifyCatalog( [ optional.Id ] );
        await router.ExecuteAsync( optional.Id );
        Assert.True( router.HasHandler( optional.Id ) && router.Unavailable( optional.Id ) is null );
        Assert.Null( Assert.Single( router.Search( optional.Id, [] ) ).DisabledReason );
        Assert.True( exactCalls == 1 && prefixCalls == 0, "The exact handler did not enable and receive the optional command" );
    }
}
