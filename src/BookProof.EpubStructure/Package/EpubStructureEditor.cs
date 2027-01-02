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
        if ( !CanOpen( package.Unavailable() ) )
            return;

        var session = Session;
        var form = PackageManifest.Read( session.Project.After! );
        if ( await host.Dialogs.ManifestAsync( host.Owner, form ) is not { } items || !ReferenceEquals( session, Session ) )
            return;
        if ( items.SequenceEqual( form.Items ) )
        {
            host.Status = EpubStructureText.ManifestUnchanged;
            return;
        }

        await ApplyFormAsync( () => session.EditManifestAsync( form, items ),
            error => host.Report( error, EpubStructureText.RibbonManifest, EpubStructureText.ManifestCouldNotBeChanged ),
            () => ControlsText.Format( EpubStructureText.ManifestChanged, items.Zip( form.Items ).Count( pair => pair.First != pair.Second ) ) );
    }

    /// <summary>
    /// Makes one of the book's images, or an imported image file, the EPUB cover in one undoable transaction. Content references and
    /// image bytes stay as they are.
    /// </summary>
    private async Task ChooseBookCoverAsync()
    {
        if ( !CanOpen( package.Unavailable() ) )
            return;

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

        await ApplyFormAsync( apply,
            error => host.Report( error, EpubStructureText.RibbonBookCover, EpubStructureText.BookCoverCouldNotBeChanged ),
            () => ControlsText.Format( EpubStructureText.BookCoverChanged, BookCover.Read( session.Project.After! ).Path ) );
    }

    /// <summary>
    /// Edits the revision's package metadata. Only the values the user changed are written, as one undoable
    /// transaction; every other element, attribute and refinement stays in the package.
    /// </summary>
    private async Task EditMetadataAsync( MetadataValue first )
    {
        if ( !CanOpen( package.Unavailable() ) )
            return;

        var session = Session;
        if ( ReadForm( () => PackageMetadata.Read( session.Project.After! ), Report ) is not { } current )
            return;

        var changed = await host.Dialogs.MetadataAsync( host.Owner, current, first );
        if ( changed is null || !ReferenceEquals( session, Session ) )
            return;
        if ( changed.SameValues( current ) )
        {
            host.Status = EpubStructureText.MetadataUnchanged;
            return;
        }

        await ApplyFormAsync( () => session.EditMetadataAsync( changed ), Report, () => EpubStructureText.MetadataChanged );
        return;

        void Report( Exception error ) => host.Report( error, EpubStructureText.Metadata, EpubStructureText.MetadataCouldNotBeChanged );
    }

    private bool CanOpen( string? refusal )
    {
        if ( refusal is null )
            return true;

        host.Status = refusal;
        return false;
    }

    private TForm? ReadForm<TForm>( Func<TForm> read, Action<Exception> report ) where TForm : class
    {
        try
        {
            return read();
        }
        catch ( Exception error ) when ( host.IsExpected( error ) )
        {
            report( error );
            return null;
        }
    }

    /// <summary>Applies a confirmed edit, reporting its success only after the workspace has refreshed.</summary>
    private async Task ApplyFormAsync( Func<Task> apply, Action<Exception> report, Func<string> changed )
    {
        try
        {
            await apply();
        }
        catch ( Exception error ) when ( host.IsExpected( error ) )
        {
            report( error );
            return;
        }

        await host.RefreshAfterStructureChangeAsync();
        host.Status = changed();
    }
}
