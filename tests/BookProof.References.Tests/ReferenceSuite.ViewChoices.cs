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

    // Shared by the status bar and inline choice checks (#686), required by the duplicate-code gate once the inline choice repeated
    // the status bar steps: the saved locator project in a temporary directory, removed afterwards.
    private static async Task WithSavedLocatorProject( string prefix, Func<EditingSession, ReferenceSystemLibrary, string, Task> check )
    {
        var directory = Directory.CreateTempSubdirectory( prefix ).FullName;
        try
        {
            var library = LocatorSystems();
            var ( session, _, _ ) = await SavedLocatorEntry( library, directory, "unchosen" );
            await check( session, library, directory );
        }
        finally
        {
            Directory.Delete( directory, true );
        }
    }

    // Same sharing: a choice is view state like the displayed scan page, recorded without an Undo step or a change of the session.
    private static void ChosenWithoutHistory( EditingSession session, Func<ReviewProject, bool, bool> show, Func<ReviewProject, bool> visible )
    {
        var ( history, version ) = ( session.HistoryCount, session.ChangeVersion );
        Assert.True( show( session.Project, true ) );
        Assert.True( visible( session.Project ) );
        Assert.Equal( ( history, version ), ( session.HistoryCount, session.ChangeVersion ) );
    }

    // Same sharing: a section of a later version is left as it was written, reads as the default and takes no choice.
    private static async Task NewerViewSectionIsKept( ReviewProject project, string directory, ReferenceSystemLibrary library, Func<ReviewProject, bool, bool> show,
        Func<ReviewProject, bool> visible )
    {
        const int later = 2;
        var data = JsonElement.Parse( """{"status":true,"inline":"margin"}""" );
        Assert.True( project.TryWriteModule( ReferenceViewSection, 1, new( later, data ) ) );
        var ( _, newer ) = await SavedAndReopened( project, directory, "newer", library );
        Assert.False( visible( newer ) );
        Assert.False( show( newer, true ) );
        Assert.True( newer.TryReadModule( ReferenceViewSection, later, out var kept ) );
        Assert.True( kept is { Version: later } && JsonElement.DeepEquals( data, kept.Data ), "The newer section was not kept as it was written" );
    }

    // The choice is off until made, survives save and reopen together with the reference systems, and is view state like the displayed
    // scan page: no Undo step and no change of the session. A section of a later version is left as it is and reads as the default.
    [ Fact( DisplayName = "The status bar choice for canonical references is saved with the project without an Undo step, and a newer section is kept" ) ]
    public Task StatusChoicePersistence() => WithSavedLocatorProject( "bookproof-reference-view-",
        async ( session, library, directory ) =>
    {
        Assert.False( ReferenceViewChoices.StatusVisible( session.Project ) );
        ChosenWithoutHistory( session, ReferenceViewChoices.ShowStatus, ReferenceViewChoices.StatusVisible );

        var ( _, chosen ) = await SavedAndReopened( session.Project, directory, "chosen", library );
        Assert.True( ReferenceViewChoices.StatusVisible( chosen ) );
        Assert.True( ReferenceViewChoices.ShowStatus( chosen, false ) );
        var ( _, cleared ) = await SavedAndReopened( chosen, directory, "cleared", library );
        Assert.False( ReferenceViewChoices.StatusVisible( cleared ) );
        await NewerViewSectionIsKept( cleared, directory, library, ReferenceViewChoices.ShowStatus, ReferenceViewChoices.StatusVisible );
    } );
}
