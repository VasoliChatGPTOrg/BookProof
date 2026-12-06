using Vipl.BookProof.App.Dialogs.References;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private Task ImportReferencesAsync() => _sourceEdits.RunAsync( async work =>
    {
        var session = Session;
        if ( await PickLiveAsync( UiText.ImportBibliographicLibrary, [ "*.bib", "*.ris", "*.json" ] ).ConfigureAwait(false) is not { } path || !Current() )
            return;
        var bytes = await Storage.ReadResourceAsync( path, work.Token ).ConfigureAwait(false);
        if ( !Current() )
            return;
        var project = session.Project.After is null ? null : session.Project.Citations;
        var local = await _runtime.LocalReferences.ReadAsync( work.Token ).ConfigureAwait(false);
        var ( localPreview, projectPreview ) = await Task.Run( () =>
            {
                var parsed = ReferenceImport.Parse( path, ReferenceImport.FileIdentity( path ), bytes.AsMemory(), work.Token );
                return ( parsed.Preview( local, work.Token ), project is null ? null : parsed.Preview( project, work.Token ) );
            },
            work.Token ).ConfigureAwait(false);
        if ( !Current() )
            return;

        var dialog = new ReferenceImportDialog( Path.GetFileName( path ), localPreview, projectPreview );
        var selected = await dialog.ShowDialog<ReferenceImportScope?>( this ).ConfigureAwait(false);
        if ( selected is null || !Current() )
            return;

        var count = localPreview.Added.Length;
        if ( selected == ReferenceImportScope.Project && project is not null && projectPreview is not null )
        {
            session.ChangeCitations( project, projectPreview.Apply( project ) );
            count = projectPreview.Added.Length;
            UpdateContentCommands();
        }
        else
        {
            await _runtime.LocalReferences.ReplaceAsync( local, localPreview.Apply( local ), work.Token ).ConfigureAwait(false);
        }
        if ( Current() )
        {
            GlobalStatus.Text = UiText.Format( UiText.ReferenceImportCompleted, count );
        }

        return;

        bool Current() => work.IsCurrent && !_closed && !FileWriteInProgress && ReferenceEquals( Session, session );
    } );
}
