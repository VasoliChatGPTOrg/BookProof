using Vipl.BookProof.Notes.Localization;

namespace Vipl.BookProof.RichContent;

// Footnotes, endnotes and the index.
public sealed partial class RichContentWorkflow<TOwner>
{
    public async Task EditNoteAsync( bool endnote )
    {
        var catalog = FootnoteCatalog.Capture( edit.Session );
        var path = edit.Buffer.Path;
        var ( target, notes ) = await edit.DescribeAsync( ( _, anchor, active, ct ) =>
            ( SourceFootnotes.Describe( catalog, path, anchor, active, ct ), endnote ? SourceFootnotes.EndnoteDocument( catalog, ct ) : null ) );
        if ( !edit.IsCurrent )
            return;
        if ( endnote && target.Existing )
        {
            edit.Report( NotesErrors.FootnoteCaretRequired );
            return;
        }

        var allowed = edit.Profile.AllowedElements;
        var canSet = allowed.Contains( HtmlTags.Anchor ) && ( target.Existing || allowed.Contains( HtmlTags.Aside ) && allowed.Contains( HtmlTags.Paragraph ) );
        var choice = await host.Dialogs.FootnoteAsync( host.Owner, notes is null ? target : target with
        {
            NotePath = notes
        }, canSet );
        if ( choice is null || !edit.CanApply( RichContentText.FootnoteEditContextChanged ) )
            return;
        var result = notes is null
            ? await edit.Session.EditFootnoteAsync( edit.Buffer, edit.Anchor, edit.Active, choice, edit.Cancellation )
            : await edit.Session.InsertEndnoteAsync( edit.Buffer, edit.Anchor, edit.Active, choice, notes, edit.Cancellation );
        await edit.ShowAsync( result, notes is null ? RichContentText.FootnoteUpdated : ControlsText.Format( RichContentText.EndnoteInserted, notes ) );
    }

    /// <summary>Removes the note reference at the caret after previewing whether its body goes with it or stays for other references.</summary>
    public async Task RemoveNoteAsync()
    {
        var catalog = FootnoteCatalog.Capture( edit.Session );
        var path = edit.Buffer.Path;
        var removal = await edit.DescribeAsync( ( _, anchor, active, ct ) => SourceFootnotes.DescribeRemoval( catalog, path, anchor, active, ct ) );
        if ( !edit.IsCurrent )
            return;
        var message = removal.RemovesBody
            ? ControlsText.Format( RichContentText.RemoveFootnoteAndBody, removal.Label, removal.NotePath, removal.Text )
            : ControlsText.Format( RichContentText.RemoveFootnoteReferenceOnly, removal.Label, removal.RemainingReferences );
        await RemoveAsync( "StudioRemoveFootnoteDialog", RichContentText.RibbonRemoveFootnote, message,
            RichContentText.FootnoteEditContextChanged, edit.Session.RemoveFootnoteAsync, RichContentText.FootnoteRemoved );
    }

    /// <summary>Preview the entries and locator changes before committing the generated index as one transaction.</summary>
    public async Task RegenerateIndexAsync()
    {
        var language = edit.Session.Project.After?.Metadata.FirstOrDefault( entry => entry.Name == "language" )?.Value;
        var catalog = FootnoteCatalog.Capture( edit.Session );
        var plan = await Task.Run( () => SourceIndex.Plan( catalog, language, edit.Cancellation ), edit.Cancellation );
        if ( !edit.IsCurrent )
            return;
        var title = RichContentText.RibbonInsertIndex;
        if ( plan.Entries.Count == 0 )
        {
            await host.Dialogs.NoticeAsync( host.Owner, title, RichContentText.NoIndexTerms );
            return;
        }
        string[] lines = [ .. plan.Entries.Select( entry => ControlsText.Format( RichContentText.IndexPreviewLine, entry.Term, entry.Places.Length ) ) ];
        var message = ControlsText.Format( RichContentText.IndexPreview, plan.Entries.Count, plan.IndexPath, plan.AddedOccurrences, plan.RemovedLocators );
        if ( !await host.Dialogs.GeneratedListAsync( host.Owner, title, message, lines ) || !edit.CanApply( RichContentText.FootnoteEditContextChanged ) )
            return;
        var result = await edit.Session.RegenerateIndexAsync( edit.Buffer, edit.Anchor, edit.Active, language, edit.Cancellation );
        await edit.ShowAsync( result, ControlsText.Format( RichContentText.IndexGenerated, plan.Entries.Count, plan.IndexPath ) );
    }

    /// <summary>Mark a selected term and link its occurrence from the index only after the term is confirmed.</summary>
    public async Task AddIndexEntryAsync()
    {
        var catalog = FootnoteCatalog.Capture( edit.Session );
        var path = edit.Buffer.Path;
        var target = await edit.DescribeAsync( ( _, anchor, active, ct ) => SourceIndex.Describe( catalog, path, anchor, active, ct ) );
        if ( !edit.IsCurrent || await host.Dialogs.IndexEntryAsync( host.Owner, target ) is not { } term || !edit.CanApply( RichContentText.FootnoteEditContextChanged ) )
            return;
        var result = await edit.Session.AddIndexEntryAsync( edit.Buffer, edit.Anchor, edit.Active, term, edit.Cancellation );
        await edit.ShowAsync( result, ControlsText.Format( RichContentText.IndexEntryAdded, term, target.IndexPath ) );
    }
}
