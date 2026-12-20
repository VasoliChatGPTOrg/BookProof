namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private Task RemoveImageAsync() => RemoveContentAsync( ImageCommands.Remove, "StudioRemoveImageDialog", UiText.RibbonRemoveImage,
        UiText.RemoveSelectedImageConfirmation, RichContentText.ImageEditContextChanged, UiText.SelectedImageRemoved, Session.RemoveImageAsync );

    private Task EditImageAsync() => RunRichContentAsync( ImageCommands.Edit, edit => edit.EditImageAsync() );

    private Task AlignImageAsync() => RunRichContentAsync( ImageCommands.Align, edit => edit.AlignImageAsync() );

    private void RegisterImageCommands()
    {
        ImageCommands images = new( ContentEditingUnavailable, () => ContextUnavailable( StudioRibbonTab.Image ), () => RibbonElement()?.LocalName == HtmlTags.Image, UiText.Lookup );
        images.Register( _commandRouter, new( EditImageAsync, AlignImageAsync, RemoveImageAsync ) );
    }
}
