namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private void RegisterMetadataCommands()
    {
        _commandRouter.Register( "metadata", EditMetadataAsync, MetadataUnavailable );
        _commandRouter.Register( "book-cover", ChooseBookCoverAsync, MetadataUnavailable );
        _commandRouter.Register( "edit-manifest", EditManifestAsync, MetadataUnavailable );
    }

    /// <summary>Edits manifest IDs, media types and properties; a renamed ID moves its package references in the same undoable transaction.</summary>
    private async Task EditManifestAsync()
    {
        if ( MetadataUnavailable() is { } reason )
        {
            GlobalStatus.Text = reason;
            return;
        }

        var session = Session;
        var form = PackageManifest.Read( session.Project.After! );
        if ( await Dialogs.ManifestAsync( this, form ) is not { } items || !ReferenceEquals( session, Session ) )
            return;
        if ( items.SequenceEqual( form.Items ) )
        {
            GlobalStatus.Text = UiText.ManifestUnchanged;
            return;
        }

        try
        {
            await session.EditManifestAsync( form, items );
        }
        catch ( Exception error ) when ( CommandFailurePolicy.IsExpected( error ) )
        {
            ShowOperationFailure( error, UiText.RibbonManifest, UiText.ManifestCouldNotBeChanged );
            return;
        }

        await RefreshAfterStructureChangeAsync();
        GlobalStatus.Text = UiText.Format( UiText.ManifestChanged, items.Zip( form.Items ).Count( pair => pair.First != pair.Second ) );
    }

    /// <summary>
    /// Makes one of the book's images, or an imported image file, the EPUB cover in one undoable transaction. Content references and
    /// image bytes stay as they are.
    /// </summary>
    private async Task ChooseBookCoverAsync()
    {
        if ( MetadataUnavailable() is { } reason )
        {
            GlobalStatus.Text = reason;
            return;
        }

        var session = Session;
        var version = session.ChangeVersion;
        if ( await Dialogs.BookCoverAsync( this, BookCover.Read( session.Project.After! ) ) is not { } choice )
            return;
        ImageAsset? asset = null;
        if ( choice.Import )
        {
            if ( await Storage.PickAsync( StorageProvider, UiText.ImportCoverImage, [ .. ImageAsset.FilePatterns ] ) is not { } file )
                return;
            asset = await Storage.ReadImageAsync( file, CancellationToken.None );
        }

        if ( !ReferenceEquals( session, Session ) || session.ChangeVersion != version )
        {
            GlobalStatus.Text = UiText.BookCoverContextChanged;
            return;
        }

        try
        {
            await session.SetCoverAsync( choice.Path, asset );
        }
        catch ( Exception error ) when ( CommandFailurePolicy.IsExpected( error ) )
        {
            ShowOperationFailure( error, UiText.RibbonBookCover, UiText.BookCoverCouldNotBeChanged );
            return;
        }

        await RefreshAfterStructureChangeAsync();
        GlobalStatus.Text = UiText.Format( UiText.BookCoverChanged, BookCover.Read( session.Project.After! ).Path );
    }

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
        catch ( Exception error ) when ( CommandFailurePolicy.IsExpected( error ) )
        {
            ShowOperationFailure( error, UiText.Metadata, UiText.MetadataCouldNotBeChanged );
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
        catch ( Exception error ) when ( CommandFailurePolicy.IsExpected( error ) )
        {
            ShowOperationFailure( error, UiText.Metadata, UiText.MetadataCouldNotBeChanged );
            return;
        }

        await RefreshAfterStructureChangeAsync();
        GlobalStatus.Text = UiText.MetadataChanged;
    }
}
