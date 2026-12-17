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
}
