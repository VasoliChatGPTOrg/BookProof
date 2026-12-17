using Vipl.BookProof.Core;
using Vipl.BookProof.Ribbon;
using Xunit;

namespace Vipl.BookProof.Ribbon.Contracts.Tests;

public sealed class ContributionTests
{
    private const StudioRibbonTab Tab = StudioRibbonTab.Publishing;

    private static WorkspaceRibbon Publish( Func<string, string> text ) => new( new( Tab, 140, () => text( "title" ) ),
        new RibbonSection( Tab,
            "export",
            30,
            () => new( text( "group" ), 0,
                new RibbonColumn( new RibbonRow( new RibbonButton( "export", text( "button" ), "export-epub", RibbonCommandSize.Large, Primary: true ) ) ) ) ) );

    // #647 and #471. Host-local language changes must not rewrite a previously created section.
    [ Fact( DisplayName = "Workspace ribbon captions follow the current host language independently" ) ]
    public void IsolatesCaptions()
    {
        var language = "en";
        var first = Publish( key => language + "-" + key );
        var second = Publish( key => "sr-" + key );
        var original = Assert.Single( first.Sections ).Create();
        language = "de";
        Assert.Equal( "de-title", first.Page.Title() );
        Assert.Equal( "sr-title", second.Page.Title() );
        Assert.Equal( "en-group", original.Caption );
    }

    // #647 and #471. Create the section after switching languages so stale button labels fail too.
    [ Fact( DisplayName = "The command identity, hierarchy and emphasis survive localization" ) ]
    public void PreservesCommandIdentity()
    {
        var language = "en";
        var ribbon = Publish( key => language + "-" + key );
        language = "de";
        var section = Assert.Single( ribbon.Sections );
        var group = section.Create();
        Assert.Equal( Tab, ribbon.Page.Tab );
        Assert.Equal( Tab, section.Tab );
        Assert.Equal( "de-group", group.Caption );
        Assert.True( group.Items is [ RibbonColumn { Items: [ RibbonRow { Items: [ RibbonButton { Id: "export", Label: "de-button", Primary: true, Size: RibbonCommandSize.Large } ] } ] } ] );
    }

    // #647 and #223 (0a615f82). Providers can use the portable contract and retain their own activation check.
    [ Fact( DisplayName = "A search provider declares its target and lifetime without the ribbon renderer" ) ]
    public async Task ScopesSearchActivation()
    {
        EditingSession owner = new();
        PlaceSearchProvider files = new( SearchCategory.Files,
            ( session, request, _, _ ) =>
            Task.FromResult<IReadOnlyList<PlaceMatch>>( [ new( SearchCategory.Files, request.Query, "", new DocumentLocation( request.Side, request.Query ) )
            {
                CanOpen = current => ReferenceEquals( session, current )
            } ] ) );
        SearchRequest request = new( BookSide.Original, null, false, FindScope.LoadedBooks, false, new(), "chapter.xhtml" );
        var match = Assert.Single( await files.FindAsync( owner, request, 1, TestContext.Current.CancellationToken ) );
        Assert.True( match.Target is DocumentLocation { Side: BookSide.Original, Path: "chapter.xhtml" } );
        Assert.NotNull( match.CanOpen );
        Assert.True( match.CanOpen( owner ) );
        Assert.False( match.CanOpen( new() ) );
    }
}
