namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private Task EditLinkAsync() => RunContentDialogAsync( "insert-link",
        async ( context, work ) =>
    {
        var input = context.Selection;
        var profile = context.Profile;
        var targets = LinkTargets.Capture( Session );
        var path = input.Source.Buffer.Path;
        var request = await Task.Run( () => new LinkDialogRequest(
                SourceLinks.Describe( input.Source.Text, input.Range.Anchor, input.Range.Active, work.Token ),
                targets.Suggestions( path, work.Token ),
                profile.AllowedElements.Contains( HtmlTags.Anchor ) && profile.AllowedAttributes.Contains( MarkupAttributes.Href ) ),
            work.Token ).ConfigureAwait(false);
        if ( !Current() )
            return;
        var choice = await Dialogs.LinkAsync( this, request ).ConfigureAwait(false);
        if ( choice is null )
            return;
        await ApplyLinkAsync( input, choice, profile, targets, UiText.LinkUpdatedDraft, Current ).ConfigureAwait(false);
        return;

        bool Current() => work.IsCurrent && CurrentContentDialog( context );
    } );

    /// <summary>
    /// Links the selected text to a chosen heading, figure, table or anchor of the book with a relative internal reference. The visible
    /// text stays as it is; cancelling or a changed selection leaves the source unchanged.
    /// </summary>
    private Task InsertCrossReferenceAsync() => RunContentDialogAsync( "insert-cross-reference",
        async ( context, work ) =>
    {
        var input = context.Selection;
        if ( input.Range.Anchor == input.Range.Active )
        {
            GlobalStatus.Text = Vipl.BookProof.Core.Localization.ErrorText.SelectLinkTextOrExistingAnchor;
            return;
        }

        var targets = LinkTargets.Capture( Session );
        var path = input.Source.Buffer.Path;
        var choices = await Task.Run( () => targets.CrossReferences( path, work.Token ), work.Token ).ConfigureAwait(false);
        if ( !Current() || await Dialogs.CrossReferenceAsync( this, choices ).ConfigureAwait(false) is not { } href )
            return;
        await ApplyLinkAsync( input, new( href ), context.Profile, targets, UiText.Format( UiText.CrossReferenceInserted, href ), Current ).ConfigureAwait(false);
        return;

        bool Current() => work.IsCurrent && CurrentContentDialog( context );
    } );

    /// <summary>Applies a confirmed link edit to the selection, or reports that the selection changed while the dialog was open.</summary>
    private async Task ApplyLinkAsync( ContentSelection input, LinkEdit edit, ValidationProfile profile, LinkTargets targets, string status, Func<bool> current )
    {
        if ( !current() )
        {
            GlobalStatus.Text = UiText.LinkContextChanged;
            return;
        }

        var path = input.Source.Buffer.Path;
        await TransformContentAsync( input, ( source, anchor, active, ct ) => SourceLinks.Apply( source, anchor, active, edit, profile, targets, path, ct ), status, current ).ConfigureAwait(false);
    }

    private void RegisterLinkCommands()
    {
        _commandRouter.Register( "insert-link", EditLinkAsync, () => ContentEditingUnavailable() );
        _commandRouter.Register( "insert-cross-reference", InsertCrossReferenceAsync, () => ContentEditingUnavailable() );
    }
}
