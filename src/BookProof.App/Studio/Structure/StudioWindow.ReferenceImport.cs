namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private Task ImportReferencesAsync() => _sourceEdits.RunAsync( async work =>
    {
        var session = Session;
        if ( await PickLiveAsync( UiText.ImportBibliographicLibrary, [ "*.bib", "*.ris", "*.json" ] ) is not { } path || !Current() )
            return;
        var bytes = await Storage.ReadResourceAsync( path, work.Token );
        if ( !Current() )
            return;
        var plan = await ReferenceImportPlan.PrepareAsync( session, _runtime.LocalReferences, path, bytes.AsMemory(), work.Token );
        if ( !Current() )
            return;

        var selected = await _runtime.ReferenceDialogs.ImportReferencesAsync( this, Path.GetFileName( path ), plan.Local, plan.Project );
        if ( !Current() )
            return;

        var count = await plan.ApplyAsync( selected, work.Token );
        if ( count == 0 || !Current() )
            return;
        if ( selected == ReferenceImportScope.Project )
        {
            UpdateContentCommands();
        }

        GlobalStatus.Text = UiText.Format( ReferenceUiText.ReferenceImportCompleted, count );
        return;

        bool Current() => work.IsCurrent && !_closed && !FileWriteInProgress && ReferenceEquals( Session, session );
    } );
}
