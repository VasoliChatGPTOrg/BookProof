using System.Text.Json;
using Xunit;

namespace Vipl.BookProof.References.Tests;

/// <summary>
/// Issue #686 ("persisted status choice", transferred from #608, whose record says "the status bar choice is not saved with the
/// project"): the choice to show the canonical references at the caret in the status bar is kept in the project and written with it.
/// </summary>
public sealed partial class ReferenceSuite
{
    /// <summary>The module section of the project manifest that holds the choice; part of the saved format.</summary>
    private const string ReferenceViewSection = "References.View";

    // The choice is off until made, survives save and reopen together with the reference systems, and is view state like the displayed
    // scan page: no Undo step and no change of the session. A section of a later version is left as it is and reads as the default.
    [ Fact( DisplayName = "The status bar choice for canonical references is saved with the project without an Undo step, and a newer section is kept" ) ]
    public async Task StatusChoicePersistence()
    {
        var directory = Directory.CreateTempSubdirectory( "bookproof-reference-view-" ).FullName;
        try
        {
            var library = LocatorSystems();
            var ( session, _, _ ) = await SavedLocatorEntry( library, directory, "unchosen" );
            Assert.False( ReferenceViewChoices.StatusVisible( session.Project ) );

            var ( history, version ) = ( session.HistoryCount, session.ChangeVersion );
            Assert.True( ReferenceViewChoices.ShowStatus( session.Project, true ) );
            Assert.True( ReferenceViewChoices.StatusVisible( session.Project ) );
            Assert.Equal( ( history, version ), ( session.HistoryCount, session.ChangeVersion ) );

            var ( _, chosen ) = await SavedAndReopened( session.Project, directory, "chosen", library );
            Assert.True( ReferenceViewChoices.StatusVisible( chosen ) );
            Assert.True( ReferenceViewChoices.ShowStatus( chosen, false ) );
            var ( _, cleared ) = await SavedAndReopened( chosen, directory, "cleared", library );
            Assert.False( ReferenceViewChoices.StatusVisible( cleared ) );

            const int later = 2;
            var data = JsonElement.Parse( """{"status":true,"inline":"margin"}""" );
            Assert.True( cleared.TryWriteModule( ReferenceViewSection, 1, new( later, data ) ) );
            var ( _, newer ) = await SavedAndReopened( cleared, directory, "newer", library );
            Assert.False( ReferenceViewChoices.StatusVisible( newer ) );
            Assert.False( ReferenceViewChoices.ShowStatus( newer, true ) );
            Assert.True( newer.TryReadModule( ReferenceViewSection, later, out var kept ) );
            Assert.True( kept is { Version: later } && JsonElement.DeepEquals( data, kept.Data ), "The newer section was not kept as it was written" );
        }
        finally
        {
            Directory.Delete( directory, true );
        }
    }
}
