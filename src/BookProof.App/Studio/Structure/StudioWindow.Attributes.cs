namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private void RegisterAttributeCommands() => _commandRouter.Register( "element-attributes", EditElementAttributesAsync, () => ContentEditingUnavailable() );

    /// <summary>
    /// Edits the attributes of the element at the selection. Applying commits pending drafts with the change as one
    /// undoable transaction that also updates every reference to a renamed ID.
    /// </summary>
    private Task EditElementAttributesAsync() => RunContentDialogAsync( "element-attributes",
        async ( context, work ) =>
    {
        var input = context.Selection;
        AttributeTarget target;
        try
        {
            target = await DescribeContentAsync( input, work, ( source, anchor, active, ct ) => ElementAttributes.Describe( input.Source.Buffer.Path, source, anchor, active, ct ) ).ConfigureAwait(false);
        }
        catch ( InvalidDataException error )
        {
            ShowOperationFailure( error, UiText.Inspector, UiText.AttributesCouldNotBeChanged );
            return;
        }

        if ( !Current() )
            return;
        var desired = await Dialogs.AttributesAsync( this, new( target, [ .. context.Profile.AllowedAttributes ] ) ).ConfigureAwait(false);
        if ( desired is null )
            return;
        if ( !Current() )
        {
            GlobalStatus.Text = UiText.AttributesContextChanged;
            return;
        }

        if ( desired.Value.SequenceEqual( target.Attributes ) )
        {
            GlobalStatus.Text = UiText.AttributesUnchanged;
            return;
        }

        try
        {
            await Session.EditElementAttributesAsync( target, desired.Value ).ConfigureAwait(false);
        }
        catch ( Exception error ) when ( CommandFailurePolicy.IsExpected( error ) )
        {
            ShowOperationFailure( error, UiText.Inspector, UiText.AttributesCouldNotBeChanged );
            return;
        }

        await RefreshLiveAsync().ConfigureAwait(false);
        GlobalStatus.Text = UiText.AttributesChanged;
        return;

        bool Current() => work.IsCurrent && CurrentContentDialog( context );
    } );
}
