using Vipl.BookProof.Core.Localization;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private Task EditFootnoteAsync() => EditNoteAsync( ApparatusCommands.Footnote, false );

    /// <summary>
    /// Inserts an endnote: a reference at the caret and a body with its backlink in the document that holds the book's endnotes, or the
    /// last spine document. Cancelling or a changed context leaves every draft as it was.
    /// </summary>
    private Task InsertEndnoteAsync() => EditNoteAsync( ApparatusCommands.Endnote, true );

    /// <summary>Creates or edits a footnote, or creates an endnote, after the note dialog confirms the label, text and backlink.</summary>
    private Task EditNoteAsync( string command, bool endnote ) => ContentEdits.RunDialogAsync( command,
        async ( context, work ) =>
    {
        var input = context.Selection;
        var catalog = FootnoteCatalog.Capture( Session );
        var path = input.Source.Buffer.Path;
        var ( target, notes ) = await SourceContentEdits.DescribeAsync( input,
            work,
            ( _, anchor, active, ct ) =>
                ( SourceFootnotes.Describe( catalog, path, anchor, active, ct ), endnote ? SourceFootnotes.EndnoteDocument( catalog, ct ) : null ) );
        if ( !Current() )
            return;
        if ( endnote && target.Existing )
        {
            GlobalStatus.Text = ErrorText.FootnoteCaretRequired;
            return;
        }

        var canSet = context.Profile.AllowedElements.Contains( HtmlTags.Anchor ) && ( target.Existing ||
            context.Profile.AllowedElements.Contains( HtmlTags.Aside ) && context.Profile.AllowedElements.Contains( HtmlTags.Paragraph ) );
        var choice = await Dialogs.FootnoteAsync( this, notes is null ? target : target with
        {
            NotePath = notes
        }, canSet );
        if ( choice is null )
            return;
        if ( !Current() )
        {
            GlobalStatus.Text = UiText.FootnoteEditContextChanged;
            return;
        }

        var ( anchorOffset, activeOffset ) = ( input.Range.Anchor, input.Range.Active );
        var result = notes is null
            ? await Session.EditFootnoteAsync( input.Source.Buffer, anchorOffset, activeOffset, choice, work.Token )
            : await Session.InsertEndnoteAsync( input.Source.Buffer, anchorOffset, activeOffset, choice, notes, work.Token );
        await ShowContentTransactionAsync( input, result, notes is null ? UiText.FootnoteUpdated : UiText.Format( UiText.EndnoteInserted, notes ) );
        return;

        bool Current() => work.IsCurrent && ContentEdits.IsCurrent( context );
    } );

    /// <summary>
    /// Marks the selected term as an index occurrence with its own ID and links it from the book's index, after the term is confirmed.
    /// Cancelling leaves the source and selection unchanged.
    /// </summary>
    /// <summary>Regenerates the index from the marked terms after a preview of its entries, additions and dropped locators.</summary>
    private Task RegenerateIndexAsync() => ContentEdits.RunDialogAsync( ApparatusCommands.Index,
        async ( context, work ) =>
    {
        var input = context.Selection;
        var language = input.Source.Book.Metadata.FirstOrDefault( entry => entry.Name == "language" )?.Value;
        var catalog = FootnoteCatalog.Capture( Session );
        var plan = await Task.Run( () => SourceIndex.Plan( catalog, language, work.Token ), work.Token );
        if ( !Current() )
            return;
        if ( plan.Entries.Count == 0 )
        {
            await new DialogViewWindow( new RibbonNoticeDialog( UiText.RibbonInsertIndex, UiText.NoIndexTerms ) ).ShowDialog( this );
            return;
        }
        string[] lines = [ .. plan.Entries.Select( entry => UiText.Format( UiText.IndexPreviewLine, entry.Term, entry.Locators ) ) ];
        var message = UiText.Format( UiText.IndexPreview, plan.Entries.Count, plan.IndexPath, plan.AddedOccurrences, plan.RemovedLocators );
        if ( !await DialogViewWindow.ShowAsync<bool>( this, new GeneratedListDialog( UiText.RibbonInsertIndex, message, lines ) ) )
            return;
        if ( !Current() )
        {
            GlobalStatus.Text = UiText.FootnoteEditContextChanged;
            return;
        }
        var result = await Session.RegenerateIndexAsync( input.Source.Buffer, input.Range.Anchor, input.Range.Active, language, work.Token );
        await ShowContentTransactionAsync( input, result, UiText.Format( UiText.IndexGenerated, plan.Entries.Count, plan.IndexPath ) );
        return;
        bool Current() => work.IsCurrent && ContentEdits.IsCurrent( context );
    } );

    private Task AddIndexEntryAsync() => ContentEdits.RunDialogAsync( ApparatusCommands.IndexEntry,
        async ( context, work ) =>
    {
        var input = context.Selection;
        var catalog = FootnoteCatalog.Capture( Session );
        var path = input.Source.Buffer.Path;
        var target = await SourceContentEdits.DescribeAsync( input, work, ( _, anchor, active, ct ) => SourceIndex.Describe( catalog, path, anchor, active, ct ) );
        if ( !Current() || await Dialogs.IndexEntryAsync( this, target ) is not { } term )
            return;
        if ( !Current() )
        {
            GlobalStatus.Text = UiText.FootnoteEditContextChanged;
            return;
        }

        var result = await Session.AddIndexEntryAsync( input.Source.Buffer, input.Range.Anchor, input.Range.Active, term, work.Token );
        await ShowContentTransactionAsync( input, result, UiText.Format( UiText.IndexEntryAdded, term, target.IndexPath ) );
        return;

        bool Current() => work.IsCurrent && ContentEdits.IsCurrent( context );
    } );

    /// <summary>Removes the note reference at the caret after previewing whether its body goes with it or stays for other references.</summary>
    private Task RemoveFootnoteAsync() => RemoveContentAsync( ApparatusCommands.Remove,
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
        var removal = await SourceContentEdits.DescribeAsync( input, work, ( _, anchor, active, ct ) => SourceFootnotes.DescribeRemoval( catalog, path, anchor, active, ct ) );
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
            GlobalStatus.Text = ErrorText.NoNumberedFootnotes;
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
        await RefreshAfterStructureChangeAsync();
        GlobalStatus.Text = UiText.Format( UiText.FootnotesRenumbered, changed );
    }

    private void RegisterFootnoteCommands()
    {
        ApparatusCommands apparatus = new( RevisionUnavailable, ContentEditingUnavailable, () => ContextUnavailable( StudioRibbonTab.Footnote ) );
        apparatus.Register( _commandRouter, new( EditFootnoteAsync, InsertEndnoteAsync, RemoveFootnoteAsync, RenumberFootnotesAsync, AddIndexEntryAsync, RegenerateIndexAsync ) );
    }
}
