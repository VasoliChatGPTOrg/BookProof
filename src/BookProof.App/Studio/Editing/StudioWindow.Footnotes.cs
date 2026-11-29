namespace BookProof.App;

public sealed partial class StudioWindow
{
    private Task EditFootnoteAsync() => RunContentDialogAsync( "insert-footnote",
        async ( context, work ) =>
    {
        var input = context.Selection;
        var catalog = FootnoteCatalog.Capture( Session );
        var path = input.Source.Buffer.Path;
        var target = await DescribeContentAsync( input, work, ( _, anchor, active, ct ) => SourceFootnotes.Describe( catalog, path, anchor, active, ct ) );
        if ( !Current() )
            return;
        var canSet = context.Profile.AllowedElements.Contains( HtmlTags.Anchor ) && ( target.Existing ||
            context.Profile.AllowedElements.Contains( HtmlTags.Aside ) && context.Profile.AllowedElements.Contains( HtmlTags.Paragraph ) );
        var choice = await Dialogs.FootnoteAsync( this, target, canSet );
        if ( choice is null )
            return;
        if ( !Current() )
        {
            GlobalStatus.Text = UiText.FootnoteEditContextChanged;
            return;
        }
        var result = await Session.EditFootnoteAsync( input.Source.Buffer, input.Range.Anchor, input.Range.Active, choice, work.Token );
        await ShowContentTransactionAsync( input, result, UiText.FootnoteUpdated );

        bool Current() => work.IsCurrent && CurrentContentDialog( context );
    } );

    /// <summary>Removes the note reference at the caret after previewing whether its body goes with it or stays for other references.</summary>
    private Task RemoveFootnoteAsync() => RemoveContentAsync( "footnote-remove",
        "StudioRemoveFootnoteDialog",
        UiText.RibbonRemoveFootnote,
        UiText.RibbonRemoveFootnote,
        UiText.FootnoteEditContextChanged,
        UiText.FootnoteRemoved,
        Session.RemoveFootnoteAsync,
        async ( input, work ) =>
    {
        var catalog = FootnoteCatalog.Capture( Session );
        var path = input.Source.Buffer.Path;
        var removal = await DescribeContentAsync( input, work, ( _, anchor, active, ct ) => SourceFootnotes.DescribeRemoval( catalog, path, anchor, active, ct ) );
        return removal.RemovesBody
            ? UiText.Format( UiText.RemoveFootnoteAndBody, removal.Label, removal.NotePath, removal.Text )
            : UiText.Format( UiText.RemoveFootnoteReferenceOnly, removal.Label, removal.RemainingReferences );
    } );

    private void RegisterFootnoteCommands()
    {
        _commandRouter.Register( "insert-footnote", EditFootnoteAsync, () => ContentEditingUnavailable() );
        _commandRouter.Register( "footnote-remove", RemoveFootnoteAsync, () => ContextUnavailable( StudioRibbonTab.Footnote ) ?? ContentEditingUnavailable() );
    }
}
