namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private Task ImportReferencesAsync() => _sourceEdits.RunAsync( async work =>
    {
        ReferenceImportWorkflow import = new( () => work.IsCurrent && !_closed && !FileWriteInProgress ? Session : null, _runtime.LocalReferences );
        var result = await import.RunAsync( patterns => PickLiveAsync( UiText.ImportBibliographicLibrary, [ .. patterns ] ),
            Storage.ReadResourceAsync,
            ( name, plan ) => _runtime.ReferenceDialogs.ImportReferencesAsync( this, name, plan.Local, plan.Project ),
            work.Token );
        if ( result is not { } imported )
            return;
        if ( imported.Destination == ReferenceImportScope.Project )
        {
            UpdateContentCommands();
        }
        GlobalStatus.Text = UiText.Format( ReferenceUiText.ReferenceImportCompleted, imported.Count );
    } );
}
