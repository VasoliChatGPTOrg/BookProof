using Microsoft.Extensions.DependencyInjection;
using Vipl.BookProof.Core;
using Vipl.BookProof.Modules;
using Xunit;

namespace Vipl.BookProof.Proofing.Tests;

public sealed partial class ProofingSuite
{
    // #646 and #464. Exclusion acts on text, bulk acceptance acts on the filtered list, and individual actions require a finding.
    [ Fact( DisplayName = "Proofing corrections resolve selection, pane, open suggestions and registry permissions independently" ) ]
    public async Task ResolvesCorrection()
    {
        await using var host = ModuleComposition.Build( new ServiceCollection(), [ new ProofingModule() ] );
        var factory = host.GetRequiredService<IServiceScopeFactory>();
        using var scope = new SessionScope<EditingSession>( factory, await Open() );
        var hasResults = false;
        var selected = false;
        var listed = false;
        var pane = "Original";
        var correction = "NoSuggestion";
        var ignored = "Resolved";
        var selection = "Empty";
        ProofingCommands navigation = new( scope.Find<ProofingSession>, () => null, () => hasResults, () => selected, key => key );
        ProofingCorrectionCommands commands = new( navigation, key => "sr " + key );
        CommandRegistry<ICommandDeclaration> router = new( () => null, () => [] );
        var calls = new List<string>();
        commands.Register( router,
            new( () => Run( "replace" ),
                () => Run( "matching" ),
                () => Run( "listed" ),
                () => calls.Add( "once" ),
                () => Run( "all" ),
                () => Run( "exclude" ),
                () => correction,
                () => ignored,
                () => pane,
                () => selection,
                () => listed ) );
        var ids = ProofingCorrectionCommands.Actions.Select( item => item.Id ).ToArray();
        Assert.True( ids is [ "ignore-once", "ignore-all", "replace-proof-issue", "replace-all-proof", "replace-listed-proof" ] );
        Assert.True( ids.All( id => router.Unavailable( id ) == "ProofingQueueRequiresCheck" ) && !router.HasHandler( "ignore-all-more" ) );
        Assert.True( await router.ExecuteAsync( "proof-no-language" ) == selection );
        selection = null;
        Assert.True( await router.ExecuteAsync( "proof-no-language" ) is null );
        hasResults = true;
        Assert.True( await router.ExecuteAsync( "replace-listed-proof" ) == pane );
        pane = null;
        Assert.True( await router.ExecuteAsync( "replace-listed-proof" ) == "sr NoProofingReplacement" );
        listed = true;
        Assert.True( router.Unavailable( "replace-listed-proof" ) is null && router.Unavailable( "replace-proof-issue" ) == "SelectProofingIssueFirst" );
        selected = true;
        Assert.True( await router.ExecuteAsync( "ignore-once" ) == ignored && await router.ExecuteAsync( "replace-all-proof" ) == correction );
        ignored = null;
        correction = null;
        foreach ( var id in ids )
        {
            Assert.True( await router.ExecuteAsync( id ) is null );
        }

        Assert.True( calls is [ "exclude", "once", "all", "replace", "matching", "listed" ] );
        return;
        Task Run( string action )
        {
            calls.Add( action );
            return Task.CompletedTask;
        }
    }

    // #464 (2638ce50) and #646. A choice belongs to the selected result and an open batch belongs to the listed suggestions.
    [ Fact( DisplayName = "A replacement keeps the provider casing and expires when the visible scope or finding changes" ) ]
    public async Task ExpiresReplacement()
    {
        await using var host = ModuleComposition.Build( new ServiceCollection(), [ new ProofingModule() ] );
        var factory = host.GetRequiredService<IServiceScopeFactory>();
        using var scope = new SessionScope<EditingSession>( factory, await Open() );
        var view = scope.Find<ProofingSession>()!;
        var active = Example( "Typo", "Type", "Typos" );
        var next = Example( "typo", "type", "typos" );
        var other = next with
        {
            Language = "sr"
        };
        Assert.True( !view.Choose( active, "unlisted" ) && view.Replacement( active ) == "Type" );
        Assert.True( view.Choose( active, "Typos" ) && view.Replacement( active ) == "Typos" );
        Assert.True( view.Replacement( active with
        {
        } ) == "Type" );
        ProofingBatch matching = new( [ active, next, other ], active, view.Replacement( active )! );
        Assert.True( matching.Choices is [ { Suggestion.After: "Typos" }, { Suggestion.After: "typos" } ] );
        Assert.True( matching.StillListed( [ active, next, other ] ) && !matching.StillListed( [ active, other ] ) );
        ProofingBatch listed = new( [ active, next, other ] );
        Assert.True( listed.Choices.Length == 3 && !listed.StillListed( [ other ] ) );
        return;
        static ProofingDiagnostic Example( string word, string first, string second ) => new( Chapter,
            new( 6, word.Length ),
            word,
            Language: "en",
            MatchText: word,
            Suggestion: new( 6, word.Length, word, first, word ),
            Kind: ProofingDiagnosticKind.Spelling )
        {
            Alternatives = [ second ]
        };
    }
}
