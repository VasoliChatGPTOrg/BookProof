namespace Vipl.BookProof.References;

/// <summary>What the commands of the bibliographic library and the citations need from their workspace.</summary>
public interface ICitationCommandHost<out TOwner> : IReferenceCommandHost<TOwner>, IContentEditHost
{
    /// <summary>Whether a file is being written, during which the project must not change.</summary>
    bool Writing { get; }

    bool CommandRefused( string id );

    /// <summary>Runs a command that may change the source, replacing the one before it.</summary>
    Task RunAsync( Func<LatestOperation.Ticket, Task> workflow );

    Task RefreshAfterDraftEditAsync();

    Task<string?> PickLibraryAsync( string title, string[] patterns );

    Task<ImmutableArray<byte>> ReadLibraryAsync( string path, CancellationToken cancellation );
}

/// <summary>
/// The commands of the bibliographic library and the citations (#386 to #394): each prepares its dialog for the present book, commits at
/// most one Undo step in the project it was opened for, and reports the result.
/// </summary>
public sealed class CitationCommands<TOwner>( ICitationCommandHost<TOwner> host, IReferenceDialogs<TOwner> dialogs, LocalReferenceLibrary device )
{
    public Task ImportAsync() => host.RunAsync( async work =>
    {
        ReferenceImportWorkflow import = new( () => host.Writing ? null : Current( work.Token ), device );
        var result = await import.RunAsync( patterns => host.PickLibraryAsync( dialogs.ImportTitle, [ .. patterns ] ),
            host.ReadLibraryAsync,
            ( name, plan ) => dialogs.ImportReferencesAsync( host.Owner, name, plan.Local, plan.Project ),
            work.Token );
        if ( result is not { } imported )
            return;
        if ( imported.Destination == ReferenceImportScope.Project )
        {
            host.UpdateContentCommands();
        }
        host.Report( ReferenceUiText.Format( ReferenceUiText.ReferenceImportCompleted, imported.Count ) );
    } );

    public Task AddAsync() => AddAsync( null );

    /// <summary>Adds a citation that cites the record with the ID <paramref name="source"/> from the start (#467).</summary>
    public Task AddAsync( string? source ) => RunAtSelectionAsync( ReferenceCommandBindings.Add,
        ( workflow, edit ) =>
    {
        var ( anchor, active ) = edit.ReadInsertion();
        return workflow.InsertAsync( new( edit.Buffer, edit.Text, anchor, active ), context => dialogs.CitationInsertAsync( host.Owner, context, source ), edit.Cancellation );
    } );

    public Task LinkAsync() => RunAtSelectionAsync( ReferenceCommandBindings.Link,
        ( workflow, edit ) => workflow.LinkAsync( Range( edit ), ( link, records ) => dialogs.CitationLinkAsync( host.Owner, link, records ), edit.Cancellation ) );

    public Task EditAsync() => RunAtSelectionAsync( ReferenceCommandBindings.Edit,
        ( workflow, edit ) => workflow.EditAsync( Range( edit ), EditItemsAsync, edit.Cancellation ) );

    /// <summary>Edits the citation with this ID, wherever the caret is (#467).</summary>
    public Task EditAsync( Guid citation ) => RunInProjectAsync( ( workflow, ct ) => workflow.EditAsync( citation, EditItemsAsync, ct ) );

    private Task<CitationItem[]?> EditItemsAsync( CitationOccurrence occurrence, IReadOnlyList<BibliographicItem> records ) => dialogs.CitationEditAsync( host.Owner, occurrence, records );

    private static CitationSourceRange Range( IContentEdit edit ) => new( edit.Buffer, edit.Text, edit.Anchor, edit.Active );

    private Task RunAtSelectionAsync( string command, Func<CitationEditWorkflow, IContentEdit, Task<CitationEditResult?>> change ) => host.RunAtSelectionAsync( command,
        async edit =>
    {
        var result = await change( new( () => edit.IsCurrent ? edit.Session : null ), edit );
        if ( result?.Source is { } source )
        {
            await edit.ShowAsync( source, result.Message );
            return;
        }
        Report( result );
    } );

    public Task UnlinkAsync() => host.CommandRefused( ReferenceCommandBindings.Unlink )
        ? Task.CompletedTask
        : RunInProjectAsync( ( workflow, ct ) => workflow.UnlinkAsync( host.Selection( editable: true ),
            ( scopes, initial ) => dialogs.UnlinkCitationsAsync( host.Owner, scopes, initial ),
            ct ) );

    /// <summary>Removes the link of the citation with this ID (#467).</summary>
    public Task UnlinkAsync( Guid citation ) => RunInProjectAsync( ( workflow, _ ) => Task.FromResult( workflow.Unlink( citation ) ) );

    /// <summary>Changes the links of the project, for which no document text is needed.</summary>
    private Task RunInProjectAsync( Func<CitationEditWorkflow, CancellationToken, Task<CitationEditResult?>> change ) => host.RunAsync( async work =>
        Report( await change( new( () => host.Writing ? null : Current( work.Token ) ), work.Token ) ) );

    private void Report( CitationEditResult? result )
    {
        if ( result is null )
            return;
        if ( result.Changed )
        {
            host.UpdateContentCommands();
        }
        host.Report( result.Message );
    }

    /// <summary>
    /// Chooses the project's citation style and locale with a preview of the book's citations in reading order. The choice changes only
    /// the project setting, as one Undo step; citation text in the book stays as it is until a refresh command applies a style.
    /// Cancelling, previewing and importing a style file change nothing.
    /// </summary>
    public Task ChooseStyleAsync() => host.RunAsync( async work =>
    {
        CitationSettingsWorkflow settings = new( () => Current( work.Token ) );
        if ( await settings.ChooseStyleAsync( options => dialogs.CitationStyleAsync( host.Owner, options ), work.Token ) is { } message )
        {
            host.Report( message );
        }
    } );

    /// <summary>
    /// Inserts the cited and explicitly included records in the project style, using the saved heading and placement (#392, #393).
    /// </summary>
    public Task InsertBibliographyAsync() => BibliographyPreview.Settings( host.Session.Project.Citations ).Placement == BibliographyPlacement.Caret
        ? InsertBibliographyAtCaretAsync()
        : PlaceBibliographyAsync();

    /// <summary>
    /// Inserts the bibliography at the caret of the editable revision document as one undoable draft edit (#393). A document or caret
    /// that changed while the dialog was open leaves the draft as it is.
    /// </summary>
    private Task InsertBibliographyAtCaretAsync() => host.RunAtSelectionAsync( ReferenceCommandBindings.Bibliography,
        async edit =>
    {
        if ( await RunBibliographyAsync( new( edit.Buffer.Path, () => edit.IsCurrent ), edit.Cancellation ) is not { } bibliography )
            return;

        await edit.TransformAsync( ( source, anchor, active, ct ) => BibliographyGeneration.Insert( edit.Book, source, anchor, active, bibliography, ct ),
            ReferenceUiText.Format( ReferenceUiText.BibliographyInserted, bibliography.Entries.Length ) );
    } );

    /// <summary>
    /// Places the bibliography after the last block of the last spine document or in a new document after it (#392), as one Undo step
    /// that keeps valid pending drafts as their own checkpoint. A book or library that changed while the dialog was open places nothing.
    /// </summary>
    private Task PlaceBibliographyAsync() => host.RunAsync( async work =>
    {
        if ( host.CommandRefused( ReferenceCommandBindings.Bibliography ) )
            return;
        await RunBibliographyAsync( null, work.Token );
    } );

    private async Task<GeneratedBibliography?> RunBibliographyAsync( BibliographyCaret? caret, CancellationToken ct )
    {
        BibliographyWorkflow workflow = new( () => Current( ct ),
            preview => dialogs.BibliographyHeadingAsync( host.Owner, preview.Bibliography, preview.Introduction, preview.CitationCount ) );
        var result = await workflow.RunAsync( caret, ct );
        if ( result.Placed )
        {
            // Refresh retires the source edit itself (#639). Its committed revision still owns the status.
            var session = host.Session;
            var revision = session.Project.After;
            await host.RefreshAfterDraftEditAsync();
            if ( host.Closed || !ReferenceEquals( host.Session, session ) || !ReferenceEquals( session.Project.After, revision ) )
                return null;
            host.UpdateContentCommands();
        }
        if ( result.Message is { } message )
        {
            host.Report( message );
        }
        return result.AtCaret;
    }

    /// <summary>Saves the bibliography options (#392, #393) as one library Undo step that preserves pending drafts.</summary>
    public Task EditBibliographySettingsAsync() => host.RunAsync( async work =>
    {
        CitationSettingsWorkflow settings = new( () => Current( work.Token ) );
        var message = await settings.EditBibliographyAsync(
            ( saved, style, records ) => dialogs.BibliographySettingsAsync( host.Owner, saved, style, records ), work.Token );
        if ( message is null )
            return;

        host.UpdateContentCommands();
        host.Report( message );
    } );

    /// <summary>
    /// Re-renders the book's generated citations and generated bibliography in the project style and reading order (#394). The plan is
    /// prepared off the UI thread and previewed change by change; only Apply commits it, as one Undo step, and a book, library or
    /// draft that changed while the preview was open refuses it. Linked citation text and edited generated citations stay as written.
    /// </summary>
    public Task RefreshAsync( Func<string?> unavailable ) => host.RunAsync( async work =>
    {
        if ( host.CommandRefused( ReferenceCommandBindings.Refresh ) )
            return;
        CitationRefreshWorkflow refresh = new( () => host.Session, unavailable, plan => dialogs.RefreshCitationsAsync( host.Owner, plan ) );
        var result = await refresh.RunAsync( work.Token );
        if ( result.Applied )
        {
            await host.RefreshAfterDraftEditAsync();
            host.UpdateContentCommands();
        }
        if ( result.Message is { } message )
        {
            host.Report( message );
        }
    } );

    /// <summary>The session while the command that asked is the latest one and its workspace is open.</summary>
    private EditingSession? Current( CancellationToken command ) => command.IsCancellationRequested || host.Closed ? null : host.Session;
}
