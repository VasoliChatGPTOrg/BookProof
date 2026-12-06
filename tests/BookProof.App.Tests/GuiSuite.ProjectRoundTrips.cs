namespace Vipl.BookProof.App.Tests;

internal sealed partial class GuiSuite
{
    /// <summary>Saves the project under the test folder and opens it again in the same window.</summary>
    private void ReopenProject( StudioWindow studio, string name )
    {
        var path = Path.Combine( TempDirectory, name );
        Pump( studio.SaveProjectToAsync( path ) );
        Pump( studio.LoadProjectLiveAsync( path ) );
    }

    /// <summary>
    /// Writes the session's project under the test folder, without the Save command, and opens it in a second Compare
    /// window, which the caller closes together with <paramref name="studio"/>.
    /// </summary>
    private StudioWindow RestoreInSecondWindow( StudioWindow studio, string name )
    {
        var path = Path.Combine( TempDirectory, name );
        Pump( studio.Session.Project.SaveAsync( path ) );
        var restored = OpenStudio();
        Pump( restored.LoadProjectLiveAsync( path ) );
        return restored;
    }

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
    /// Saves the project and exports the Revision under the test folder with the base name <paramref name="name"/>, then
    /// reads the saved project and the exported book back from disk.
    /// </summary>
    private ( ReviewProject Project, Book Revision ) SaveAndExport( StudioWindow studio, string name )
    {
        var project = Path.Combine( TempDirectory, name + ReviewProject.FileExtension );
        var epub = Path.Combine( TempDirectory, name + ".epub" );
        Pump( studio.SaveProjectToAsync( project ) );
        Pump( studio.ExportRevisionToAsync( epub ) );
        var opening = ReviewProject.LoadAsync( project );
        Pump( opening );
        var reading = Book.LoadAsync( epub );
        Pump( reading );
        return ( opening.GetAwaiter().GetResult(), reading.GetAwaiter().GetResult() );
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
                    await release.Task.ConfigureAwait(false);
                    await saved.SaveAsync( target ).ConfigureAwait(false);
                };
        var path = Path.Combine( TempDirectory, name );
        var saving = studio.SaveProjectToAsync( path );
        Pump( entered.Task );
        return ( path, saving, release );
    }
}
