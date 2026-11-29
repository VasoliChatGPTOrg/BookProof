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

    /// <summary>
    /// Previews renumbered labels from the committed revision, then renumbers with the user's exclusions in one Undo step; a revision
    /// that changed while the preview was open is refused.
    /// </summary>
    private async Task RenumberFootnotesAsync()
    {
        var session = Session;
        var version = session.ChangeVersion;
        var catalog = FootnoteCatalog.Capture( session );
        if ( FootnoteNumbering.Preview( catalog, ImmutableHashSet<string>.Empty ).Labels.IsEmpty )
        {
            GlobalStatus.Text = Core.Localization.ErrorText.NoNumberedFootnotes;
            return;
        }

        var excluded = await Dialogs.FootnoteNumberingAsync( this, keys => FootnoteNumbering.Preview( catalog, keys ) );
        if ( excluded is null )
            return;
        if ( !ReferenceEquals( session, Session ) || session.ChangeVersion != version )
        {
            GlobalStatus.Text = UiText.FootnoteEditContextChanged;
            return;
        }

        var changed = await session.RenumberFootnotesAsync( excluded );
        await RefreshLiveAsync();
        GlobalStatus.Text = UiText.Format( UiText.FootnotesRenumbered, changed );
    }

    private void RegisterFootnoteCommands()
    {
        _commandRouter.Register( "footnote-renumber", RenumberFootnotesAsync, RevisionUnavailable );
        _commandRouter.Register( "insert-footnote", EditFootnoteAsync, () => ContentEditingUnavailable() );
        _commandRouter.Register( "footnote-remove", RemoveFootnoteAsync, () => ContextUnavailable( StudioRibbonTab.Footnote ) ?? ContentEditingUnavailable() );
    }
}
