namespace BookProof.App;

public sealed partial class StudioWindow
{
    private Task EditImageAsync() => RunContentDialogAsync( "insert-image",
        async ( context, work ) =>
    {
        var input = context.Selection;
        var profile = context.Profile;
        var resources = input.Source.Book.GetResourceCatalog().Where( resource => resource.Group == ResourceGroup.Images ).ToImmutableArray();
        var target = await Task.Run( () => SourceImages.Describe( input.Source.Text, input.Range.Anchor, input.Range.Active, work.Token ), work.Token );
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
            if ( State.ActiveSide == input.Source.Buffer.Side && State.ActivePath == input.Source.Buffer.Path )
            {
                SetContentSelection( input.Source.Buffer, result );
            }
            await RefreshLiveAsync( false );
            if ( ContentUsesCode && Views[ input.Source.Buffer.Side ].Editors.TryGetValue( input.Source.Buffer.Path, out var code ) &&
                State.ActiveSide == input.Source.Buffer.Side && State.ActivePath == input.Source.Buffer.Path )
            {
                new SourceSelection( result.Anchor, result.Active ).Restore( code, true );
            }
            GlobalStatus.Text = UiText.ImageImportedWithManifest;
            return;
        }
        var resource = resources.SingleOrDefault( item => item.Path == choice.Image.Path ) ?? throw new InvalidDataException( UiText.ChooseBookImage );
        await TransformContentAsync( input,
            ( source, anchor, active, ct ) => SourceImages.Apply( source, anchor, active, choice.Image, resource, input.Source.Buffer.Path, profile, ct ),
            UiText.ImageUpdatedDraft,
            Current );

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

    private void RegisterImageCommands() => _commandRouter.Register( "insert-image", EditImageAsync, () => ContentEditingUnavailable() );
}
