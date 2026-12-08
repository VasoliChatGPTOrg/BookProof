using Vipl.BookProof.App.Dialogs.References;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private const string InsertBibliographyCommand = "insert-bibliography";
    private const string BibliographySettingsCommand = "bibliography-settings";

    /// <summary>The project's saved bibliography settings, or the defaults: the localized heading as h2 at the caret, as #393 inserted it.</summary>
    private BibliographySettings ProjectBibliographySettings => Session.Project.Citations.Bibliography ?? new( UiText.BibliographyDefaultHeading );

    /// <summary>
    /// Why Insert bibliography is unavailable. At the caret it needs an editable revision document; placed at the end of the book or in
    /// its own document it needs only a revision. Both need linked citations.
    /// </summary>
    private string? InsertBibliographyUnavailable() =>
        ( ProjectBibliographySettings.Placement == BibliographyPlacement.Caret ? ContentEditingUnavailable() : RevisionUnavailable() ) ??
        ( Session.Project.Citations.Occurrences.IsEmpty ? UiText.NoLinkedCitations : null );

    /// <summary>
    /// Inserts the bibliography of the records the book cites, in the project style and order, with the heading and placement of the
    /// project's bibliography settings (#392). The book holds one generated bibliography; the original book, the citation library and
    /// citation text are not changed.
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
        if ( await AskBibliographyAsync( style => UiText.Format( UiText.BibliographyIntro, style, context.Selection.Source.Buffer.Path ), work, Current ) is not { } bibliography )
            return;
        if ( !Current() )
        {
            GlobalStatus.Text = UiText.BibliographyContextChanged;
            return;
        }

        await TransformContentAsync( context.Selection,
            ( source, anchor, active, ct ) => BibliographyGeneration.Insert( source, anchor, active, bibliography, ct ),
            UiText.Format( UiText.BibliographyInserted, bibliography.Entries.Length ),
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
        var ( library, revision ) = ( session.Project.Citations, session.Project.After! );
        var version = session.ChangeVersion;
        var placement = ProjectBibliographySettings.Placement;
        if ( revision.Documents.LastOrDefault( document => revision.CanEditSource( document.Path ) )?.Path is not { } last )
        {
            GlobalStatus.Text = Core.Localization.ErrorText.BibliographyNeedsEditableDocument;
            return;
        }

        var intro = placement == BibliographyPlacement.EndOfBook ? UiText.BibliographyIntroEndOfBook : UiText.BibliographyIntroOwnDocument;
        if ( await AskBibliographyAsync( style => UiText.Format( intro, style, last ), work, Current ) is not { } bibliography )
            return;
        if ( !Current() )
        {
            GlobalStatus.Text = UiText.BibliographyContextChanged;
            return;
        }

        var path = await session.PlaceBibliographyAsync( bibliography, placement, work.Token );
        await RefreshLiveAsync( false );
        UpdateContentCommands();
        GlobalStatus.Text = UiText.Format( UiText.BibliographyPlaced, bibliography.Entries.Length, path );
        return;

        bool Current() => work.IsCurrent && !_closed && ReferenceEquals( Session, session ) && ReferenceEquals( session.Project.Citations, library ) &&
            session.ChangeVersion == version;
    } );

    /// <summary>
    /// Previews the bibliography of the cited records in the project style with the saved heading and asks to insert it; returns it with
    /// the heading the reader confirmed, or null when the book already holds one, the reader cancelled or the work is no longer current.
    /// <paramref name="intro"/> describes where it goes for the title of the style.
    /// </summary>
    private async Task<GeneratedBibliography?> AskBibliographyAsync( Func<string, string> intro, LatestOperation.Ticket work, Func<bool> current )
    {
        var library = Session.Project.Citations;
        var revision = Session.Project.After!;
        var settings = ProjectBibliographySettings;
        // The project style comes from the one style seam; a saved style that cannot be resolved refuses with its reason.
        var ( choice, scope, existing ) = await Task.Run( () => ( CitationStyles.Choice( library, work.Token ), CitationScope.Collect( library, revision, work.Token ),
            BibliographyGeneration.GeneratedIn( revision ) ), work.Token );
        if ( !current() )
            return null;
        if ( existing is not null )
        {
            GlobalStatus.Text = Core.Localization.ErrorText.Format( Core.Localization.ErrorText.BibliographyAlreadyGenerated, existing );
            return null;
        }

        var preview = await Task.Run( () => BibliographyGeneration.Prepare( scope, choice, settings.Heading, settings.HeadingLevel, work.Token ), work.Token );
        if ( !current() )
            return null;
        var dialog = new BibliographyDialog( preview, intro( choice.Option.Title ), scope.Occurrences.Length );
        if ( await dialog.ShowDialog<string?>( this ) is not { } heading )
            return null;
        return BibliographyGeneration.Prepare( scope, choice, heading, settings.HeadingLevel, work.Token );
    }

    /// <summary>
    /// Edits the project's bibliography heading, heading level and placement (#392). Previewing and cancelling change nothing; Use
    /// settings commits only the library setting, as one Undo step that keeps pending drafts. The book changes when Insert bibliography
    /// or Refresh uses the settings.
    /// </summary>
    private Task EditBibliographySettingsAsync() => _sourceEdits.RunAsync( async work =>
    {
        var session = Session;
        var library = session.Project.Citations;
        var saved = ProjectBibliographySettings;
        var style = await Task.Run( () => CitationStyleCatalog.Resolve( library, work.Token ), work.Token );
        if ( !Current() )
            return;

        var dialog = new BibliographySettingsDialog( saved, style.Option, style.Problem );
        if ( await dialog.ShowDialog<BibliographySettings?>( this ) is not { } chosen || !Current() )
            return;

        session.ChangeCitations( library, library with
        {
            Bibliography = chosen
        } );
        UpdateContentCommands();
        GlobalStatus.Text = UiText.BibliographySettingsChanged;
        return;

        bool Current() => work.IsCurrent && !_closed && ReferenceEquals( Session, session ) && ReferenceEquals( session.Project.Citations, library );
    } );
}
