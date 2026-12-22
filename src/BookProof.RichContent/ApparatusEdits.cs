using Vipl.BookProof.Notes.Localization;

namespace Vipl.BookProof.RichContent;

/// <summary>One note or index request, bound to the original selection until the user confirms or cancels.</summary>
public sealed class ApparatusEdits( EditingSession session, SourceBuffer buffer, int anchor, int active, Func<bool> current,
    Action<string> report, Func<SourceStructureResult, string, Task> present, CancellationToken cancellation )
{
    public async Task EditNoteAsync( bool endnote, Func<SourceFootnoteTarget, bool, Task<FootnoteEdit?>> ask )
    {
        var catalog = FootnoteCatalog.Capture( session );
        var profile = session.Project.Profile;
        var ( target, notes ) = await Task.Run( () =>
            ( SourceFootnotes.Describe( catalog, buffer.Path, anchor, active, cancellation ),
                endnote ? SourceFootnotes.EndnoteDocument( catalog, cancellation ) : null ), cancellation );
        if ( !current() )
            return;
        if ( endnote && target.Existing )
        {
            report( NotesErrors.FootnoteCaretRequired );
            return;
        }

        var canSet = profile.AllowedElements.Contains( HtmlTags.Anchor ) && ( target.Existing ||
            profile.AllowedElements.Contains( HtmlTags.Aside ) && profile.AllowedElements.Contains( HtmlTags.Paragraph ) );
        var choice = await ask( notes is null ? target : target with
        {
            NotePath = notes
        }, canSet );
        if ( choice is null || !CanApply() )
            return;
        var result = notes is null
            ? await session.EditFootnoteAsync( buffer, anchor, active, choice, cancellation )
            : await session.InsertEndnoteAsync( buffer, anchor, active, choice, notes, cancellation );
        await present( result, notes is null ? RichContentText.FootnoteUpdated : ControlsText.Format( RichContentText.EndnoteInserted, notes ) );
    }

    /// <summary>Preview the entries and locator changes before committing the generated index as one transaction.</summary>
    public async Task RegenerateIndexAsync( Func<DialogView, Task<object?>> show )
    {
        var language = session.Project.After?.Metadata.FirstOrDefault( entry => entry.Name == "language" )?.Value;
        var catalog = FootnoteCatalog.Capture( session );
        var plan = await Task.Run( () => SourceIndex.Plan( catalog, language, cancellation ), cancellation );
        if ( !current() )
            return;
        if ( plan.Entries.Count == 0 )
        {
            await show( new RibbonNoticeDialog( RichContentText.RibbonInsertIndex, RichContentText.NoIndexTerms ) );
            return;
        }
        string[] lines = [ .. plan.Entries.Select( entry => ControlsText.Format( RichContentText.IndexPreviewLine, entry.Term, entry.Locators ) ) ];
        var message = ControlsText.Format( RichContentText.IndexPreview, plan.Entries.Count, plan.IndexPath, plan.AddedOccurrences, plan.RemovedLocators );
        if ( await show( new GeneratedListDialog( RichContentText.RibbonInsertIndex, message, lines ) ) is not true || !CanApply() )
            return;
        var result = await session.RegenerateIndexAsync( buffer, anchor, active, language, cancellation );
        await present( result, ControlsText.Format( RichContentText.IndexGenerated, plan.Entries.Count, plan.IndexPath ) );
    }

    /// <summary>Mark a selected term and link its occurrence from the index only after the term is confirmed.</summary>
    public async Task AddIndexEntryAsync( Func<SourceIndexTarget, Task<string?>> ask )
    {
        var catalog = FootnoteCatalog.Capture( session );
        var target = await Task.Run( () => SourceIndex.Describe( catalog, buffer.Path, anchor, active, cancellation ), cancellation );
        if ( !current() || await ask( target ) is not { } term || !CanApply() )
            return;
        var result = await session.AddIndexEntryAsync( buffer, anchor, active, term, cancellation );
        await present( result, ControlsText.Format( RichContentText.IndexEntryAdded, term, target.IndexPath ) );
    }

    /// <summary>
    /// Previews renumbered labels of the committed revision, then renumbers with the user's exclusions in one Undo step. Refuses a
    /// revision that changed while the preview was open. The result is the outcome to report, or null when cancelled.
    /// </summary>
    public static async Task<string?> RenumberAsync( EditingSession session, Func<bool> active,
        Func<Func<IReadOnlySet<string>, FootnoteNumberingPreview>, Task<ImmutableHashSet<string>?>> ask, Func<Task> refresh )
    {
        var version = session.ChangeVersion;
        var catalog = FootnoteCatalog.Capture( session );
        if ( Preview( ImmutableHashSet<string>.Empty ).Labels.IsEmpty )
            return NotesErrors.NoNumberedFootnotes;
        if ( await ask( Preview ) is not { } excluded )
            return null;
        if ( !active() || session.ChangeVersion != version )
            return RichContentText.FootnoteEditContextChanged;
        var changed = await session.RenumberFootnotesAsync( excluded );
        await refresh();
        return ControlsText.Format( RichContentText.FootnotesRenumbered, changed );

        FootnoteNumberingPreview Preview( IReadOnlySet<string> keys ) => FootnoteNumbering.Preview( catalog, keys );
    }

    private bool CanApply()
    {
        if ( current() )
            return true;
        report( RichContentText.FootnoteEditContextChanged );
        return false;
    }

    public static string DescribeRemoval( SourceFootnoteRemoval removal ) => removal.RemovesBody
        ? ControlsText.Format( RichContentText.RemoveFootnoteAndBody, removal.Label, removal.NotePath, removal.Text )
        : ControlsText.Format( RichContentText.RemoveFootnoteReferenceOnly, removal.Label, removal.RemainingReferences );
}
