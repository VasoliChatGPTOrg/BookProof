namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private Task EditImageAsync() => ContentEdits.RunDialogAsync( ImageCommands.Edit,
        async ( context, work ) =>
    {
        var input = context.Selection;
        var profile = context.Profile;
        var resources = input.Source.Book.GetResourceCatalog().Where( resource => resource.Group == ResourceGroup.Images ).ToImmutableArray();
        var target = await SourceContentEdits.DescribeAsync( input, work, SourceImages.Describe );
        if ( !Current() )
            return;
        var path = CurrentImagePath( input.Source.Buffer.Path, target.Reference, resources );
        var canSet = profile.AllowedElements.Contains( HtmlTags.Image ) && new[] { MarkupAttributes.Src, MarkupAttributes.Alt }.All( profile.AllowedAttributes.Contains );
        var choice = await Dialogs.ImageAsync( this, new( target, path, resources, canSet ) );
        if ( choice is null )
            return;
        if ( !Current() )
        {
            GlobalStatus.Text = UiText.ImageEditContextChanged;
            return;
        }
        if ( choice.Asset is not null || !BookImages.IsRegistered( input.Source.Book, choice.Image.Path ) )
        {
            var result = await Session.ImportImageAsync( input.Source.Buffer, input.Range.Anchor, input.Range.Active, choice.Image, choice.Asset, work.Token );
            await ShowContentTransactionAsync( input, result, UiText.ImageImportedWithManifest );
            return;
        }
        var resource = resources.SingleOrDefault( item => item.Path == choice.Image.Path ) ?? throw new InvalidDataException( RichContentText.ChooseBookImage );
        await ContentEdits.TransformAsync( input,
            ( source, anchor, active, ct ) => SourceImages.Apply( source, anchor, active, choice.Image, resource, input.Source.Buffer.Path, profile, ct ),
            UiText.ImageUpdatedDraft,
            Current );
        return;

        bool Current() => work.IsCurrent && ContentEdits.IsCurrent( context );
    } );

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

    private Task RemoveImageAsync() => RemoveContentAsync( ImageCommands.Remove, "StudioRemoveImageDialog", UiText.RibbonRemoveImage,
        UiText.RemoveSelectedImageConfirmation, UiText.ImageEditContextChanged, UiText.SelectedImageRemoved, Session.RemoveImageAsync );

    private Task AlignImageAsync() => ContentEdits.RunDialogAsync( ImageCommands.Align,
        async ( context, work ) =>
    {
        var input = context.Selection;
        if ( !await SourceContentEdits.DescribeAsync( input, work, SourceImages.CanAlign ) || !ContentEdits.IsCurrent( context ) )
            return;
        var alignment = await DialogViewWindow.ShowAsync<string?>( this, new ImageAlignmentDialog() );
        if ( alignment is null )
            return;
        if ( !work.IsCurrent || !ContentEdits.IsCurrent( context ) )
        {
            GlobalStatus.Text = UiText.ImageEditContextChanged;
            return;
        }
        var change = await Session.AlignImageAsync( input.Source.Buffer, input.Range.Anchor, input.Range.Active, alignment, work.Token );
        await ShowContentTransactionAsync( input, change, UiText.ImageAlignmentApplied );
    } );

    private void RegisterImageCommands()
    {
        ImageCommands images = new( ContentEditingUnavailable, () => ContextUnavailable( StudioRibbonTab.Image ), () => RibbonElement()?.LocalName == HtmlTags.Image, UiText.Lookup );
        images.Register( _commandRouter, new( EditImageAsync, AlignImageAsync, RemoveImageAsync ) );
    }
}
