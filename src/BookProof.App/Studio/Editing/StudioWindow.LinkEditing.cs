namespace BookProof.App;

public sealed partial class StudioWindow
{
    private Task EditLinkAsync() => _sourceEdits.RunAsync( async work =>
    {
        if ( CommandRefused( "insert-link" ) )
            return;
        var input = CaptureContentSelection();
        var version = Session.ChangeVersion;
        var profile = Session.Project.Profile;
        var targets = LinkTargets.Capture( Session );
        var path = input.Source.Buffer.Path;
        var request = await Task.Run( () => new LinkDialogRequest(
            SourceLinks.Describe( input.Source.Text, input.Range.Anchor, input.Range.Active, work.Token ),
            targets.Suggestions( path, work.Token ),
            profile.AllowedElements.Contains( HtmlTags.Anchor ) && profile.AllowedAttributes.Contains( MarkupAttributes.Href ) ),
            work.Token );
        if ( !Current() )
            return;
        var choice = await Dialogs.LinkAsync( this, request );
        if ( choice is null )
            return;
        if ( !Current() )
        {
            GlobalStatus.Text = UiText.LinkContextChanged;
            return;
        }
        await TransformContentAsync( input, ( source, anchor, active, ct ) => SourceLinks.Apply( source, anchor, active, choice, profile, targets, path, ct ),
            UiText.LinkUpdatedDraft, Current );

        bool Current() => work.IsCurrent && CurrentContentSelection( input ) && version == Session.ChangeVersion;
    } );

    private void RegisterLinkCommands() => _commandRouter.Register( "insert-link", EditLinkAsync, () => ContentEditingUnavailable() );
}
