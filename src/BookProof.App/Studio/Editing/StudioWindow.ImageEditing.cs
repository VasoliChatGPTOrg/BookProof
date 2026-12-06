namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private Task EditImageAsync() => RunContentDialogAsync( "insert-image",
        async ( context, work ) =>
    {
        var input = context.Selection;
        var profile = context.Profile;
        var resources = input.Source.Book.GetResourceCatalog().Where( resource => resource.Group == ResourceGroup.Images ).ToImmutableArray();
        var target = await DescribeContentAsync( input, work, SourceImages.Describe ).ConfigureAwait(false);
        if ( !Current() )
            return;
        var path = CurrentImagePath( input.Source.Buffer.Path, target.Reference, resources );
        var canSet = profile.AllowedElements.Contains( HtmlTags.Image ) && new[] { MarkupAttributes.Src, MarkupAttributes.Alt }.All( profile.AllowedAttributes.Contains );
        var choice = await Dialogs.ImageAsync( this, new( target, path, resources, canSet ) ).ConfigureAwait(false);
        if ( choice is null )
            return;
        if ( !Current() )
        {
            GlobalStatus.Text = UiText.ImageEditContextChanged;
            return;
        }
        if ( choice.Asset is not null || !BookImages.IsRegistered( input.Source.Book, choice.Image.Path ) )
        {
            var result = await Session.ImportImageAsync( input.Source.Buffer, input.Range.Anchor, input.Range.Active, choice.Image, choice.Asset, work.Token ).ConfigureAwait(false);
            await ShowContentTransactionAsync( input, result, UiText.ImageImportedWithManifest ).ConfigureAwait(false);
            return;
        }
        var resource = resources.SingleOrDefault( item => item.Path == choice.Image.Path ) ?? throw new InvalidDataException( UiText.ChooseBookImage );
        await TransformContentAsync( input,
            ( source, anchor, active, ct ) => SourceImages.Apply( source, anchor, active, choice.Image, resource, input.Source.Buffer.Path, profile, ct ),
            UiText.ImageUpdatedDraft,
            Current ).ConfigureAwait(false);
        return;

        bool Current() => work.IsCurrent && CurrentContentDialog( context );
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

    private Task RemoveImageAsync() => RemoveContentAsync( "image-remove", "StudioRemoveImageDialog", UiText.RibbonRemoveImage,
        UiText.RemoveSelectedImageConfirmation, UiText.ImageEditContextChanged, UiText.SelectedImageRemoved, Session.RemoveImageAsync );

    private Task AlignImageAsync() => RunContentDialogAsync( "image-align",
        async ( context, work ) =>
    {
        var input = context.Selection;
        if ( !await DescribeContentAsync( input, work, SourceImages.CanAlign ).ConfigureAwait(false) || !CurrentContentDialog( context ) )
            return;
        var alignment = await new ImageAlignmentDialog().ShowDialog<string?>( this ).ConfigureAwait(false);
        if ( alignment is null )
            return;
        if ( !work.IsCurrent || !CurrentContentDialog( context ) )
        {
            GlobalStatus.Text = UiText.ImageEditContextChanged;
            return;
        }
        var change = await Session.AlignImageAsync( input.Source.Buffer, input.Range.Anchor, input.Range.Active, alignment, work.Token ).ConfigureAwait(false);
        await ShowContentTransactionAsync( input, change, UiText.ImageAlignmentApplied ).ConfigureAwait(false);
    } );

    private void RegisterImageCommands()
    {
        _commandRouter.Register( "insert-image", EditImageAsync, ContentEditingUnavailable );
        _commandRouter.Register( "image-align", AlignImageAsync, () => ContentEditingUnavailable() ?? ContextUnavailable( StudioRibbonTab.Image ) );
        _commandRouter.Register( "image-remove", RemoveImageAsync, () => ContentEditingUnavailable() ?? ( RibbonElement()?.LocalName == HtmlTags.Image ? null : UiText.SelectMatchingDocumentObject ) );
    }
}
