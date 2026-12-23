using Vipl.BookProof.EpubNavigation;

namespace Vipl.BookProof.EpubStructure;

/// <summary>Applies the edited package and navigation forms to the session from which they were opened.</summary>
public sealed partial class EpubStructureEditor<TOwner>( IEpubStructureHost<TOwner> host, PackageCommands package ) : IStructureEditor
{
    private EditingSession Session => host.Session;

    public void RegisterPackage<T>( CommandRegistry<T> router ) where T : ICommandDeclaration
        => package.Register( router, new( EditMetadataAsync, ChooseBookCoverAsync, EditManifestAsync ) );

    /// <summary>Edits manifest IDs, media types and properties; a renamed ID moves its package references in the same undoable transaction.</summary>
    private async Task EditManifestAsync()
    {
        if ( package.Unavailable() is { } reason )
        {
            host.Status = reason;
            return;
        }

        var session = Session;
        var form = PackageManifest.Read( session.Project.After! );
        if ( await host.Dialogs.ManifestAsync( host.Owner, form ) is not { } items || !ReferenceEquals( session, Session ) )
            return;
        if ( items.SequenceEqual( form.Items ) )
        {
            host.Status = EpubStructureText.ManifestUnchanged;
            return;
        }

        try
        {
            await session.EditManifestAsync( form, items );
        }
        catch ( Exception error ) when ( host.IsExpected( error ) )
        {
            host.Report( error, EpubStructureText.RibbonManifest, EpubStructureText.ManifestCouldNotBeChanged );
            return;
        }

        await host.RefreshAfterStructureChangeAsync();
        host.Status = ControlsText.Format( EpubStructureText.ManifestChanged, items.Zip( form.Items ).Count( pair => pair.First != pair.Second ) );
    }

    /// <summary>
    /// Makes one of the book's images, or an imported image file, the EPUB cover in one undoable transaction. Content references and
    /// image bytes stay as they are.
    /// </summary>
    private async Task ChooseBookCoverAsync()
    {
        if ( package.Unavailable() is { } reason )
        {
            host.Status = reason;
            return;
        }

        var session = Session;
        var version = session.ChangeVersion;
        if ( await host.Dialogs.BookCoverAsync( host.Owner, BookCover.Read( session.Project.After! ) ) is not { } choice )
            return;
        if ( await host.PrepareCoverAsync( session, choice ) is not { } apply )
            return;
        if ( !ReferenceEquals( session, Session ) || session.ChangeVersion != version )
        {
            host.Status = EpubStructureText.BookCoverContextChanged;
            return;
        }

        try
        {
            await apply();
        }
        catch ( Exception error ) when ( host.IsExpected( error ) )
        {
            host.Report( error, EpubStructureText.RibbonBookCover, EpubStructureText.BookCoverCouldNotBeChanged );
            return;
        }

        await host.RefreshAfterStructureChangeAsync();
        host.Status = ControlsText.Format( EpubStructureText.BookCoverChanged, BookCover.Read( session.Project.After! ).Path );
    }

    /// <summary>
    /// Edits the revision's package metadata. Only the values the user changed are written, as one undoable
    /// transaction; every other element, attribute and refinement stays in the package.
    /// </summary>
    private async Task EditMetadataAsync()
    {
        if ( package.Unavailable() is { } reason )
        {
            host.Status = reason;
            return;
        }

        var session = Session;
        MetadataForm current;
        try
        {
            current = PackageMetadata.Read( session.Project.After! );
        }
        catch ( Exception error ) when ( host.IsExpected( error ) )
        {
            host.Report( error, EpubStructureText.Metadata, EpubStructureText.MetadataCouldNotBeChanged );
            return;
        }

        var changed = await host.Dialogs.MetadataAsync( host.Owner, current );
        if ( changed is null || !ReferenceEquals( session, Session ) )
            return;
        if ( changed.SameValues( current ) )
        {
            host.Status = EpubStructureText.MetadataUnchanged;
            return;
        }

        try
        {
            await session.EditMetadataAsync( changed );
        }
        catch ( Exception error ) when ( host.IsExpected( error ) )
        {
            host.Report( error, EpubStructureText.Metadata, EpubStructureText.MetadataCouldNotBeChanged );
            return;
        }

        await host.RefreshAfterStructureChangeAsync();
        host.Status = EpubStructureText.MetadataChanged;
    }
}
