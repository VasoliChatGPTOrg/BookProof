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
        var project = session.Project.After is null ? null : session.Project.Citations;
        var local = await _runtime.LocalReferences.ReadAsync( work.Token );
        var ( localPreview, projectPreview ) = await Task.Run( () =>
            {
                var parsed = ReferenceImport.Parse( path, ReferenceImport.FileIdentity( path ), bytes.AsMemory(), work.Token );
                return ( parsed.Preview( local, work.Token ), project is null ? null : parsed.Preview( project, work.Token ) );
            },
            work.Token );
        if ( !Current() )
            return;

        var selected = await _runtime.ReferenceDialogs.ImportReferencesAsync( this, Path.GetFileName( path ), localPreview, projectPreview );
        if ( selected is null || !Current() )
            return;

        int count;
        switch ( selected )
        {
            case ReferenceImportScope.Project when project is not null && projectPreview is not null:
                session.ChangeCitations( project, projectPreview.Apply( project ) );
                count = projectPreview.Added.Length;
                UpdateContentCommands();
                break;
            case ReferenceImportScope.Local:
                if ( !await _runtime.LocalReferences.TryReplaceAsync( local, localPreview.Apply( local ), work.Token ) )
                {
                    throw new InvalidDataException( ReferenceUiText.LocalReferenceLibraryChanged );
                }
                count = localPreview.Added.Length;
                break;
            default:
                return;
        }
        if ( Current() )
        {
            GlobalStatus.Text = UiText.Format( ReferenceUiText.ReferenceImportCompleted, count );
        }

        return;

        bool Current() => work.IsCurrent && !_closed && !FileWriteInProgress && ReferenceEquals( Session, session );
    } );
}
