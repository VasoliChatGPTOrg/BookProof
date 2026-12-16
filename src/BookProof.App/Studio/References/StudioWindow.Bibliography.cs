namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    /// <summary>The project's saved bibliography settings, or the defaults: the localized heading as h2 at the caret, as #393 inserted it.</summary>
    private BibliographySettings ProjectBibliographySettings => BibliographyPreview.Settings( Session.Project.Citations );

    /// <summary>
    /// Inserts the cited and explicitly included records in the project style, using the saved heading and placement (#392, #393).
    /// </summary>
    private Task InsertBibliographyAsync() => ProjectBibliographySettings.Placement == BibliographyPlacement.Caret
        ? InsertBibliographyAtCaretAsync()
        : PlaceBibliographyAsync();

    /// <summary>
    /// Inserts the bibliography at the caret of the editable revision document as one undoable draft edit (#393). A document or caret
    /// that changed while the dialog was open leaves the draft as it is.
    /// </summary>
    private Task InsertBibliographyAtCaretAsync() => ContentEdits.RunDialogAsync( ReferenceCommandBindings.Bibliography,
        async ( context, work ) =>
    {
        var path = context.Selection.Source.Buffer.Path;
        if ( await RunBibliographyAsync( work, new( path, Current ) ) is not { } bibliography )
            return;

        await ContentEdits.TransformAsync( context.Selection,
            ( source, anchor, active, ct ) => BibliographyGeneration.Insert( context.Selection.Source.Book, source, anchor, active, bibliography, ct ),
            UiText.Format( ReferenceUiText.BibliographyInserted, bibliography.Entries.Length ),
            Current );
        return;

        bool Current() => work.IsCurrent && ContentEdits.IsCurrent( context );
    } );

    /// <summary>
    /// Places the bibliography after the last block of the last spine document or in a new document after it (#392), as one Undo step
    /// that keeps valid pending drafts as their own checkpoint. A book or library that changed while the dialog was open places nothing.
    /// </summary>
    private Task PlaceBibliographyAsync() => _sourceEdits.RunAsync( async work =>
    {
        if ( CommandRefused( ReferenceCommandBindings.Bibliography ) )
            return;
        await RunBibliographyAsync( work, null );
    } );

    private async Task<GeneratedBibliography?> RunBibliographyAsync( LatestOperation.Ticket work, BibliographyCaret? caret )
    {
        var workflow = new BibliographyWorkflow( () => work.IsCurrent && !_closed ? Session : null,
            preview => _runtime.ReferenceDialogs.BibliographyHeadingAsync( this, preview.Bibliography, preview.Introduction, preview.CitationCount ) );
        var result = await workflow.RunAsync( caret, work.Token );
        if ( result.Placed )
        {
            // Refresh retires the source edit itself (#639). Its committed revision still owns the status.
            var session = Session;
            var revision = session.Project.After;
            await RefreshAfterDraftEditAsync();
            if ( _closed || !ReferenceEquals( Session, session ) || !ReferenceEquals( session.Project.After, revision ) )
                return null;
            UpdateContentCommands();
        }
        if ( result.Message is { } message )
        {
            GlobalStatus.Text = message;
        }
        return result.AtCaret;
    }

    /// <summary>
    /// Saves the bibliography options (#392, #393) as one library Undo step that preserves pending drafts.
    /// </summary>
    private Task EditBibliographySettingsAsync() => _sourceEdits.RunAsync( async work =>
    {
        var settings = new CitationSettingsWorkflow( () => work.IsCurrent && !_closed ? Session : null );
        var message = await settings.EditBibliographyAsync(
            ( saved, style, records ) => _runtime.ReferenceDialogs.BibliographySettingsAsync( this, saved, style, records ), work.Token );
        if ( message is null )
            return;

        UpdateContentCommands();
        GlobalStatus.Text = message;
    } );
}
