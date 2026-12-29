using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.Modules;
using Vipl.BookProof.Navigation.Localization;
using Vipl.BookProof.Ribbon;
using Vipl.BookProof.SourceModel;
using Xunit;

namespace Vipl.BookProof.Navigation.Tests;

public sealed partial class NavigationSuite
{
    private static KeptSearch Search( string query, bool matchCase = false ) => new( FindScope.Revision, false, new( matchCase ), query );

    // #709, V18 "Saved searches". The same text with other options is another search. Past the limit the oldest one leaves.
    [ Fact( DisplayName = "A view keeps each search once and drops the oldest past its limit" ) ]
    public async Task KeepsSearches()
    {
        await using var host = NavigationHost();
        using var view = OpenView( host.GetRequiredService<IServiceScopeFactory>(), new(), out var find );
        find.Keep( Search( "first" ) );
        find.Keep( Search( "second" ) );
        find.Keep( Search( "first" ) );
        find.Keep( Search( "first", true ) );
        Assert.Equal( [ Search( "second" ), Search( "first" ), Search( "first", true ) ], find.Kept );
        find.Forget( Search( "first" ) );
        Assert.Equal( [ Search( "second" ), Search( "first", true ) ], find.Kept );

        foreach ( var number in Enumerable.Range( 0, FindSession.MaximumKept ) )
        {
            find.Keep( Search( "next " + number ) );
        }
        Assert.Equal( FindSession.MaximumKept, find.Kept.Length );
        Assert.Equal( Search( "next 0" ), find.Kept[ 0 ] );
    }

    // #709. Unavailable actions say why. A saved search belongs to one view's project, as its results do (#684).
    [ Fact( DisplayName = "Saving and choosing a search explain why they are unavailable" ) ]
    public async Task ExplainsSavedSearches()
    {
        await using var host = NavigationHost();
        var factory = host.GetRequiredService<IServiceScopeFactory>();
        using var view = OpenView( factory, new(), out var first );
        using var other = OpenView( factory, new(), out var second );
        FindSession? active = null;
        KeptSearch? shown = null;
        var chosen = 0;
        CommandRegistry<ICommandDeclaration> router = new( () => null, () => [] );
        new KeptSearchCommands( () => active, () => shown ).Register( router, () => active!.Keep( shown! ), () =>
        {
            chosen ++;
            return Task.CompletedTask;
        } );
        Assert.Equal( NavigationText.FindNotIncluded, router.Unavailable( KeptSearchCommands.Keep ) );
        Assert.Equal( NavigationText.FindNotIncluded, router.Unavailable( KeptSearchCommands.Kept ) );

        active = first;
        Assert.Equal( NavigationText.SelectASearchTargetAndEnterText, await router.ExecuteAsync( KeptSearchCommands.Keep ) );
        Assert.Equal( NavigationText.FindNoSavedSearches, await router.ExecuteAsync( KeptSearchCommands.Kept ) );
        shown = Search( "scent" );
        Assert.Null( await router.ExecuteAsync( KeptSearchCommands.Keep ) );
        Assert.Equal( NavigationText.FindSearchAlreadySaved, await router.ExecuteAsync( KeptSearchCommands.Keep ) );
        Assert.Null( await router.ExecuteAsync( KeptSearchCommands.Kept ) );
        Assert.Equal( 1, chosen );

        active = second;
        Assert.Null( router.Unavailable( KeptSearchCommands.Keep ) );
        Assert.Equal( NavigationText.FindNoSavedSearches, router.Unavailable( KeptSearchCommands.Kept ) );
    }
}
