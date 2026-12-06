namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private Task EditFootnoteAsync() => EditNoteAsync( "insert-footnote", false );

    /// <summary>
    /// Inserts an endnote: a reference at the caret and a body with its backlink in the document that holds the book's endnotes, or the
    /// last spine document. Cancelling or a changed context leaves every draft as it was.
    /// </summary>
    private Task InsertEndnoteAsync() => EditNoteAsync( "insert-endnote", true );

    /// <summary>Creates or edits a footnote, or creates an endnote, after the note dialog confirms the label, text and backlink.</summary>
    private Task EditNoteAsync( string command, bool endnote ) => RunContentDialogAsync( command,
        async ( context, work ) =>
    {
        var input = context.Selection;
        var catalog = FootnoteCatalog.Capture( Session );
        var path = input.Source.Buffer.Path;
        var ( target, notes ) = await DescribeContentAsync( input,
            work,
            ( _, anchor, active, ct ) =>
                ( SourceFootnotes.Describe( catalog, path, anchor, active, ct ), endnote ? SourceFootnotes.EndnoteDocument( catalog, ct ) : null ) ).ConfigureAwait(false);
        if ( !Current() )
            return;
        if ( endnote && target.Existing )
        {
            GlobalStatus.Text = Vipl.BookProof.Core.Localization.ErrorText.FootnoteCaretRequired;
            return;
        }

        var canSet = context.Profile.AllowedElements.Contains( HtmlTags.Anchor ) && ( target.Existing ||
            context.Profile.AllowedElements.Contains( HtmlTags.Aside ) && context.Profile.AllowedElements.Contains( HtmlTags.Paragraph ) );
        var choice = await Dialogs.FootnoteAsync( this, notes is null ? target : target with
        {
            NotePath = notes
        }, canSet ).ConfigureAwait(false);
        if ( choice is null )
            return;
        if ( !Current() )
        {
            GlobalStatus.Text = UiText.FootnoteEditContextChanged;
            return;
        }

        var ( anchorOffset, activeOffset ) = ( input.Range.Anchor, input.Range.Active );
        var result = notes is null
            ? await Session.EditFootnoteAsync( input.Source.Buffer, anchorOffset, activeOffset, choice, work.Token ).ConfigureAwait(false)
            : await Session.InsertEndnoteAsync( input.Source.Buffer, anchorOffset, activeOffset, choice, notes, work.Token ).ConfigureAwait(false);
        await ShowContentTransactionAsync( input, result, notes is null ? UiText.FootnoteUpdated : UiText.Format( UiText.EndnoteInserted, notes ) ).ConfigureAwait(false);
        return;

        bool Current() => work.IsCurrent && CurrentContentDialog( context );
    } );

    /// <summary>
    /// Marks the selected term as an index occurrence with its own ID and links it from the book's index, after the term is confirmed.
    /// Cancelling leaves the source and selection unchanged.
    /// </summary>
    /// <summary>Regenerates the index from the marked terms after a preview of its entries, additions and dropped locators.</summary>
    private Task RegenerateIndexAsync() => RunContentDialogAsync( "insert-index",
        async ( context, work ) =>
    {
        var input = context.Selection;
        var language = input.Source.Book.Metadata.FirstOrDefault( entry => entry.Name == "language" )?.Value;
        var catalog = FootnoteCatalog.Capture( Session );
        var plan = await Task.Run( () => SourceIndex.Plan( catalog, language, work.Token ), work.Token ).ConfigureAwait(false);
        if ( !Current() )
            return;
        if ( plan.Entries.Count == 0 )
        {
            await new RibbonNoticeDialog( UiText.RibbonInsertIndex, UiText.NoIndexTerms ).ShowDialog( this ).ConfigureAwait(false);
            return;
        }
        string[] lines = [ .. plan.Entries.Select( entry => UiText.Format( UiText.IndexPreviewLine, entry.Term, entry.Locators ) ) ];
        var message = UiText.Format( UiText.IndexPreview, plan.Entries.Count, plan.IndexPath, plan.AddedOccurrences, plan.RemovedLocators );
        if ( !await new Vipl.BookProof.App.Dialogs.Publication.GeneratedListDialog( UiText.RibbonInsertIndex, message, lines ).ShowDialog<bool>( this ).ConfigureAwait(false) )
            return;
        if ( !Current() )
        {
            GlobalStatus.Text = UiText.FootnoteEditContextChanged;
            return;
        }
        var result = await Session.RegenerateIndexAsync( input.Source.Buffer, input.Range.Anchor, input.Range.Active, language, work.Token ).ConfigureAwait(false);
        await ShowContentTransactionAsync( input, result, UiText.Format( UiText.IndexGenerated, plan.Entries.Count, plan.IndexPath ) ).ConfigureAwait(false);
        return;
        bool Current() => work.IsCurrent && CurrentContentDialog( context );
    } );

    private Task AddIndexEntryAsync() => RunContentDialogAsync( "insert-index-entry",
        async ( context, work ) =>
    {
        var input = context.Selection;
        var catalog = FootnoteCatalog.Capture( Session );
        var path = input.Source.Buffer.Path;
        var target = await DescribeContentAsync( input, work, ( _, anchor, active, ct ) => SourceIndex.Describe( catalog, path, anchor, active, ct ) ).ConfigureAwait(false);
        if ( !Current() || await Dialogs.IndexEntryAsync( this, target ).ConfigureAwait(false) is not { } term )
            return;
        if ( !Current() )
        {
            GlobalStatus.Text = UiText.FootnoteEditContextChanged;
            return;
        }

        var result = await Session.AddIndexEntryAsync( input.Source.Buffer, input.Range.Anchor, input.Range.Active, term, work.Token ).ConfigureAwait(false);
        await ShowContentTransactionAsync( input, result, UiText.Format( UiText.IndexEntryAdded, term, target.IndexPath ) ).ConfigureAwait(false);
        return;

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
        var removal = await DescribeContentAsync( input, work, ( _, anchor, active, ct ) => SourceFootnotes.DescribeRemoval( catalog, path, anchor, active, ct ) ).ConfigureAwait(false);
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

        var excluded = await Dialogs.FootnoteNumberingAsync( this, keys => FootnoteNumbering.Preview( catalog, keys ) ).ConfigureAwait(false);
        if ( excluded is null )
            return;
        if ( !ReferenceEquals( session, Session ) || session.ChangeVersion != version )
        {
            GlobalStatus.Text = UiText.FootnoteEditContextChanged;
            return;
        }

        var changed = await session.RenumberFootnotesAsync( excluded ).ConfigureAwait(false);
        await RefreshLiveAsync().ConfigureAwait(false);
        GlobalStatus.Text = UiText.Format( UiText.FootnotesRenumbered, changed );
    }

    private void RegisterFootnoteCommands()
    {
        _commandRouter.Register( "footnote-renumber", RenumberFootnotesAsync, RevisionUnavailable );
        _commandRouter.Register( "insert-footnote", EditFootnoteAsync, () => ContentEditingUnavailable() );
        _commandRouter.Register( "insert-endnote", InsertEndnoteAsync, () => ContentEditingUnavailable() );
        _commandRouter.Register( "insert-index-entry", AddIndexEntryAsync, () => ContentEditingUnavailable() );
        _commandRouter.Register( "insert-index", RegenerateIndexAsync, ContentEditingUnavailable );
        _commandRouter.Register( "footnote-remove", RemoveFootnoteAsync, () => ContextUnavailable( StudioRibbonTab.Footnote ) ?? ContentEditingUnavailable() );
    }
}
