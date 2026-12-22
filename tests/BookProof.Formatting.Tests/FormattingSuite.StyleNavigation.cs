using Xunit;

namespace Vipl.BookProof.Formatting.Tests;

public sealed partial class FormattingSuite
{
    // #466, #599, #677. A class inspection and the two usage commands must share the same draft offsets. The Classes pane took
    // the place of the inventory dialog (#599, "docked Styles surface"), so the first use opens from what the pane reads.
    [ Fact ]
    public async Task StyleCommandsNavigateTheLiveDraft()
    {
        var library = await LibraryAsync();
        await library.ApplyAsync( library.Lead.Id, 1 );
        library.Host.SelectedStyleId = library.Lead.Id;
        var buffer = library.Session.Open( Revision, LibraryChapter );
        var draft = buffer.Draft.Replace( "Alpha", "Longer opening paragraph", StringComparison.Ordinal );
        library.Session.UpdateDraft( buffer, draft );
        var history = library.Session.HistoryCount;
        library.Dialogs.Usage = entries => Assert.Single( Assert.Single( entries ).Uses );
        await library.Workflows.FindInstancesAsync( library.Lead.Id );
        library.Dialogs.Usage = entries => Assert.Single( entries.Single( entry => entry.Style.Id == library.Lead.Id ).Uses );
        await library.Workflows.ShowUsageAsync();
        var inventory = Inventory( library.Session );
        var lead = inventory.Classes.Single( entry => entry.ClassName == library.Lead.ClassName );
        await library.Workflows.OpenAsync( inventory.Sources, Assert.IsType<StyleClassEffect>( inventory.Effect( lead ) ).Use.Location, "opened", "refused" );
        Assert.Equal( "opened", library.LastReport );
        Assert.Equal( 3, library.Host.Locations.Count );
        Assert.All( library.Host.Locations,
            location =>
        {
            Assert.Equal( Revision, location.Side );
            Assert.Equal( LibraryChapter, location.Path );
            Assert.Equal( 1, location.BlockIndex );
            Assert.Equal( library.Host.Locations[ 0 ].SourceOffset, location.SourceOffset );
        } );
        Assert.Equal( draft, buffer.Draft );
        Assert.Equal( history, library.Session.HistoryCount );
    }

    // #599. An invalid draft still has a valid preview but its visible offsets cannot be used for navigation.
    [ Theory ]
    [ InlineData( true ) ]
    [ InlineData( false ) ]
    public async Task StyleNavigationRejectsInvalidDraftAfterSelection( bool inventory )
    {
        var library = await LibraryAsync();
        await library.ApplyAsync( library.Lead.Id, 0 );
        var buffer = library.Session.Open( Revision, LibraryChapter );
        library.Dialogs.Usage = entries =>
        {
            library.Session.UpdateDraft( buffer, "<broken" );
            return Assert.Single( entries.Single( entry => entry.Style.Id == library.Lead.Id ).Uses );
        };
        if ( inventory )
        {
            var sources = Inventory( library.Session ).Sources;
            library.Session.UpdateDraft( buffer, "<broken" );
            await library.Workflows.OpenAsync( sources, new( Revision, LibraryChapter ), "opened", "refused" );
        }
        else
        {
            await library.Workflows.ShowUsageAsync();
        }

        Assert.Empty( library.Host.Locations );
        Assert.Equal( inventory ? "refused" : FormattingText.StyleUsageContextChanged, library.LastReport );
        Assert.Equal( "<broken", buffer.Draft );
    }
}
