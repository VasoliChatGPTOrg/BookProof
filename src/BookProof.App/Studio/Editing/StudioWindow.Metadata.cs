using System.Xml;

namespace BookProof.App;

public sealed partial class StudioWindow
{
    private void RegisterMetadataCommands() => _commandRouter.Register( "metadata", EditMetadataAsync, MetadataUnavailable );

    private string? MetadataUnavailable()
    {
        if ( Session.Project.After is not { } revision || !PackageMetadata.CanEdit( revision ) )
            return UiText.OpenAnEPUBRevisionToEditItsMetadata;
        return Session.FindBuffer( BookSide.Revision, revision.PackagePath ) is { Modified: true } ? UiText.ApplyOrDiscardThePackageDraftFirst : null;
    }

    /// <summary>
    /// Edits the revision's package metadata. Only the values the user changed are written, as one undoable
    /// transaction; every other element, attribute and refinement stays in the package.
    /// </summary>
    private async Task EditMetadataAsync()
    {
        if ( MetadataUnavailable() is { } reason )
        {
            GlobalStatus.Text = reason;
            return;
        }

        var session = Session;
        MetadataForm current;
        try
        {
            current = PackageMetadata.Read( session.Project.After! );
        }
        catch ( Exception error ) when ( error is InvalidDataException or XmlException )
        {
            GlobalStatus.Text = UiText.Format( UiText.MetadataCouldNotBeChanged, error.Message );
            return;
        }

        var changed = await Dialogs.MetadataAsync( this, current );
        if ( changed is null || !ReferenceEquals( session, Session ) )
            return;
        if ( changed.SameValues( current ) )
        {
            GlobalStatus.Text = UiText.MetadataUnchanged;
            return;
        }

        try
        {
            await session.EditMetadataAsync( changed );
        }
        catch ( Exception error ) when ( error is InvalidDataException or InvalidOperationException )
        {
            GlobalStatus.Text = UiText.Format( UiText.MetadataCouldNotBeChanged, error.Message );
            return;
        }

        await RefreshLiveAsync();
        GlobalStatus.Text = UiText.MetadataChanged;
    }
}
