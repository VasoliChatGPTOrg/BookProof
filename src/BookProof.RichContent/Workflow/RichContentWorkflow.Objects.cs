namespace Vipl.BookProof.RichContent;

// Images, tables and their captions.
public sealed partial class RichContentWorkflow<TOwner>
{
    /// <param name="first">The field where the dialog starts.</param>
    public async Task EditImageAsync( ImageField first = ImageField.File )
    {
        var profile = edit.Profile;
        var resources = edit.Book.GetResourceCatalog().Where( resource => resource.Group == ResourceGroup.Images ).ToImmutableArray();
        var target = await edit.DescribeAsync( SourceImages.Describe );
        if ( !edit.IsCurrent )
            return;
        var path = CurrentImagePath( edit.Buffer.Path, target.Reference, resources );
        var canSet = profile.AllowedElements.Contains( HtmlTags.Image ) && new[] { MarkupAttributes.Src, MarkupAttributes.Alt }.All( profile.AllowedAttributes.Contains );
        var choice = await host.Dialogs.ImageAsync( host.Owner, new( target, path, resources, canSet, first ) );
        if ( choice is null || !edit.CanApply( RichContentText.ImageEditContextChanged ) )
            return;
        if ( choice.Asset is not null || !BookImages.IsRegistered( edit.Book, choice.Image.Path ) )
        {
            var result = await edit.Session.ImportImageAsync( edit.Buffer, edit.Anchor, edit.Active, choice.Image, choice.Asset, edit.Cancellation );
            await edit.ShowAsync( result, RichContentText.ImageImportedWithManifest );
            return;
        }
        var resource = resources.SingleOrDefault( item => item.Path == choice.Image.Path ) ?? throw new InvalidDataException( RichContentText.ChooseBookImage );
        await edit.TransformAsync(
            ( source, anchor, active, ct ) => SourceImages.Apply( source, anchor, active, choice.Image, resource, edit.Buffer.Path, profile, ct ),
            RichContentText.ImageUpdatedDraft );
    }

    private static string? CurrentImagePath( string path, string reference, ImmutableArray<BookResource> resources )
    {
        if ( reference.Length == 0 || Book.IsRemote( reference ) )
            return null;
        try
        {
            var target = Book.ResolvePath( path, reference );
            return resources.Any( resource => resource.Path == target ) ? target : null;
        }
        catch ( InvalidDataException )
        {
            return null;
        }
    }

    public async Task AlignImageAsync()
    {
        if ( !await edit.DescribeAsync( SourceImages.CanAlign ) || !edit.IsCurrent )
            return;
        var alignment = await host.Dialogs.ImageAlignmentAsync( host.Owner );
        if ( alignment is null || !edit.CanApply( RichContentText.ImageEditContextChanged ) )
            return;
        var change = await edit.Session.AlignImageAsync( edit.Buffer, edit.Anchor, edit.Active, alignment, edit.Cancellation );
        await edit.ShowAsync( change, RichContentText.ImageAlignmentApplied );
    }

    public Task RemoveImageAsync() => RemoveAsync( "StudioRemoveImageDialog", RichContentText.RibbonRemoveImage, RichContentText.RemoveSelectedImageConfirmation,
        RichContentText.ImageEditContextChanged, edit.Session.RemoveImageAsync, RichContentText.SelectedImageRemoved );

    /// <summary>Confirms a removal and commits it as one transaction at the same place.</summary>
    private async Task RemoveAsync( string dialog, string title, string message, string stale,
        Func<SourceBuffer, int, int, CancellationToken, Task<SourceStructureResult>> remove, string status )
    {
        if ( !await host.Dialogs.ConfirmRemovalAsync( host.Owner, dialog, title, message ) || !edit.CanApply( stale ) )
            return;
        var result = await remove( edit.Buffer, edit.Anchor, edit.Active, edit.Cancellation );
        await edit.ShowAsync( result, status );
    }

    /// <summary>Inserts a table or a caption after a dialog. The other operations change the table at the selection directly.</summary>
    public async Task EditTableAsync( TableCommand command )
    {
        TableEdit? choice = new( command.Operation );
        if ( command.OpensDialog )
        {
            var target = await edit.DescribeAsync( SourceTables.Describe );
            if ( !edit.IsCurrent )
                return;
            if ( command.Operation == TableOperation.Caption && !target.Existing )
            {
                throw new InvalidDataException( RichContentText.SelectTableCellFirst );
            }
            choice = await host.Dialogs.TableAsync( host.Owner, target, command.Operation );
            if ( choice is null || !edit.CanApply( RichContentText.TableEditContextChanged ) )
                return;
        }
        await edit.TransformAsync( ( source, anchor, active, ct ) => SourceTables.Apply( source, anchor, active, choice, edit.Profile, ct ),
            RichContentText.TableUpdatedDraft );
    }

    public Task DeleteTableAsync() => RemoveAsync( "StudioDeleteTableDialog", RichContentText.RibbonDeleteTable, RichContentText.DeleteSelectedTableConfirmation,
        RichContentText.TableEditContextChanged, edit.Session.DeleteTableAsync, RichContentText.SelectedTableDeleted );

    public async Task EditCaptionAsync()
    {
        var target = await edit.DescribeAsync( SourceCaptions.Describe );
        if ( target is null || !edit.IsCurrent )
            return;
        var text = await host.Dialogs.CaptionAsync( host.Owner, target );
        if ( text is null || text == target.Text || !edit.CanApply( RichContentText.TableEditContextChanged ) )
            return;
        var result = await edit.Session.ApplyCaptionAsync( edit.Buffer, edit.Anchor, edit.Active, text, edit.Cancellation );
        await edit.ShowAsync( result, RichContentText.CaptionApplied );
    }

    /// <summary>
    /// Generates the list of figures from the book's captions after a preview. Figures without a unique identifier are
    /// listed without a link and counted in the result, so nothing is linked to a guessed target.
    /// </summary>
    public async Task GenerateFigureListAsync()
    {
        var title = RichContentText.RibbonListOfFigures;
        var figures = await Task.Run( () => FigureList.Discover( edit.Book, edit.Cancellation ), edit.Cancellation );
        if ( !edit.IsCurrent )
            return;
        if ( figures.Length == 0 )
        {
            await host.Dialogs.NoticeAsync( host.Owner, title, RichContentText.NoCaptionedFigures );
            return;
        }
        var unlinked = figures.Count( figure => figure.Id is null );
        string[] lines = [ .. figures.Select( ( figure, index ) => ControlsText.Format( RichContentText.FigureListPreviewLine, index + 1, figure.Label, figure.Path ) ) ];
        var message = unlinked == 0 ? ControlsText.Format( RichContentText.FigureListPreview, figures.Length ) : ControlsText.Format( RichContentText.FigureListPreviewUnlinked, figures.Length, unlinked );
        if ( !await host.Dialogs.GeneratedListAsync( host.Owner, title, message, lines ) || !edit.CanApply( RichContentText.TableEditContextChanged ) )
            return;
        var result = await edit.Session.ApplyFigureListAsync( edit.Buffer, edit.Anchor, edit.Active, title, figures, edit.Cancellation );
        await edit.ShowAsync( result, ControlsText.Format( RichContentText.FigureListGenerated, figures.Length ) );
    }
}
