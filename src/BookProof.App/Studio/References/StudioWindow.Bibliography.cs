namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private const string InsertBibliographyCommand = "insert-bibliography";
    private const string BibliographySettingsCommand = "bibliography-settings";

    /// <summary>The project's saved bibliography settings, or the defaults: the localized heading as h2 at the caret, as #393 inserted it.</summary>
    private BibliographySettings ProjectBibliographySettings => BibliographyPreview.Settings( Session.Project.Citations );

    /// <summary>
    /// Why Insert bibliography is unavailable. At the caret it needs an editable spine document; placed at the end of the book or in
    /// its own document it needs only a revision. Both need linked citations or explicitly included records.
    /// </summary>
    private string? InsertBibliographyUnavailable() =>
        ( ProjectBibliographySettings.Placement == BibliographyPlacement.Caret ? BibliographyCaretUnavailable() : RevisionUnavailable() ) ??
        ( Session.Project.Citations.Occurrences.IsEmpty && ProjectBibliographySettings.AdditionalItems.IsEmpty ? ReferenceUiText.BibliographyNeedsRecords : null );

    private string? BibliographyCaretUnavailable() => ContentEditingUnavailable() ??
        ( Session.Project.After!.Documents.Any( document => document.Path == State.ActivePath ) ? null : ReferenceUiText.BibliographyNeedsReadingOrder );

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
    private Task InsertBibliographyAtCaretAsync() => RunContentDialogAsync( InsertBibliographyCommand,
        async ( context, work ) =>
    {
        var path = context.Selection.Source.Buffer.Path;
        if ( await AskBibliographyAsync( work, Current, path ) is not { } bibliography )
            return;

        await TransformContentAsync( context.Selection,
            ( source, anchor, active, ct ) => BibliographyGeneration.Insert( context.Selection.Source.Book, source, anchor, active, bibliography, ct ),
            UiText.Format( ReferenceUiText.BibliographyInserted, bibliography.Entries.Length ),
            Current );
        return;

        bool Current() => work.IsCurrent && CurrentContentDialog( context );
    } );

    /// <summary>
    /// Places the bibliography after the last block of the last spine document or in a new document after it (#392), as one Undo step
    /// that keeps valid pending drafts as their own checkpoint. A book or library that changed while the dialog was open places nothing.
    /// </summary>
    private Task PlaceBibliographyAsync() => _sourceEdits.RunAsync( async work =>
    {
        if ( CommandRefused( InsertBibliographyCommand ) )
            return;
        var session = Session;
        var library = session.Project.Citations;
        var version = session.ChangeVersion;
        var placement = ProjectBibliographySettings.Placement;
        if ( await AskBibliographyAsync( work, Current ) is not { } bibliography )
            return;

        var path = await session.PlaceBibliographyAsync( bibliography, placement, work.Token );
        await RefreshAfterDraftEditAsync();
        UpdateContentCommands();
        GlobalStatus.Text = UiText.Format( ReferenceUiText.BibliographyPlaced, bibliography.Entries.Length, path );
        return;

        bool Current() => work.IsCurrent && !_closed && ReferenceEquals( Session, session ) && ReferenceEquals( session.Project.Citations, library ) &&
            session.ChangeVersion == version;
    } );

    /// <summary>Keep both the preview and the confirmed heading tied to the original editor context.</summary>
    private async Task<GeneratedBibliography?> AskBibliographyAsync( LatestOperation.Ticket work, Func<bool> current, string? caretDocument = null )
    {
        BibliographyPreview preview;
        try
        {
            preview = await BibliographyPreview.PrepareAsync( Session, caretDocument, work.Token );
        }
        catch ( BookOperationRefusedException refused )
        {
            if ( current() )
            {
                GlobalStatus.Text = refused.Message;
            }
            return null;
        }
        if ( !current() )
            return null;

        var heading = await _runtime.ReferenceDialogs.BibliographyHeadingAsync( this, preview.Bibliography, preview.Introduction, preview.CitationCount );
        if ( heading is null )
            return null;
        if ( current() )
            return preview.Bibliography.WithHeading( heading );

        GlobalStatus.Text = ReferenceUiText.BibliographyContextChanged;
        return null;
    }

    /// <summary>
    /// Saves the bibliography options (#392, #393) as one library Undo step that preserves pending drafts.
    /// </summary>
    private Task EditBibliographySettingsAsync() => _sourceEdits.RunAsync( async work =>
    {
        var session = Session;
        var library = session.Project.Citations;
        var saved = ProjectBibliographySettings;
        var style = await Task.Run( () => CitationStyleCatalog.Resolve( library, work.Token ), work.Token );
        if ( !Current() )
            return;

        if ( await _runtime.ReferenceDialogs.BibliographySettingsAsync( this, saved, style, library.Items ) is not { } chosen || !Current() )
            return;

        session.ChangeCitations( library, library with
        {
            Bibliography = chosen
        } );
        UpdateContentCommands();
        GlobalStatus.Text = ReferenceUiText.BibliographySettingsChanged;
        return;

        bool Current() => work.IsCurrent && !_closed && ReferenceEquals( Session, session ) && ReferenceEquals( session.Project.Citations, library );
    } );
}
