

namespace Vipl.BookProof.App.Tests;

public sealed partial class ShellChecks
{
    /// <summary>Saves the project under the test folder, closes the window and opens the project in a new Edit window.</summary>
    private StudioWindow ReopenAfterClosing( StudioWindow studio, string name )
    {
        var path = Path.Combine( TempDirectory, name );
        Pump( studio.SaveProjectToAsync( path ) );
        studio.CloseTestSession();
        var reopened = OpenStudio( "edit" );
        Pump( reopened.LoadProjectLiveAsync( path ) );
        return reopened;
    }

    /// <summary>
    /// Starts saving the project under the test folder and holds the save once it reaches the file write, until the caller
    /// completes <c>Release</c>; <c>Saving</c> is the pending Save command.
    /// </summary>
    private ( string Path, Task Saving, TaskCompletionSource Release ) StartHeldSave( StudioWindow studio, string name )
    {
        var entered = new TaskCompletionSource( TaskCreationOptions.RunContinuationsAsynchronously );
        var release = new TaskCompletionSource( TaskCreationOptions.RunContinuationsAsynchronously );
        studio.Files.SaveProject = async ( saved, target ) =>
                {
                    entered.SetResult();
                    await release.Task;
                    await saved.SaveAsync( target );
                };
        var path = Path.Combine( TempDirectory, name );
        var saving = studio.SaveProjectToAsync( path );
        Pump( entered.Task );
        return ( path, saving, release );
    }
}
