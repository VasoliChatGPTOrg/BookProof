using Vipl.BookProof.App.Dialogs.References;
using Vipl.BookProof.Core.Localization;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private const string InsertBibliographyCommand = "insert-bibliography";
    private const string BibliographySettingsCommand = "bibliography-settings";

    /// <summary>The project's saved bibliography settings, or the defaults: the localized heading as h2 at the caret, as #393 inserted it.</summary>
    private BibliographySettings ProjectBibliographySettings => Session.Project.Citations.Bibliography ?? new( ReferenceUiText.BibliographyDefaultHeading );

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
        if ( await AskBibliographyAsync( style => UiText.Format( ReferenceUiText.BibliographyIntro, style, path ), work, Current, path ) is not { } bibliography )
            return;
        if ( !Current() )
        {
            GlobalStatus.Text = ReferenceUiText.BibliographyContextChanged;
            return;
        }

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
        var ( library, revision ) = ( session.Project.Citations, session.Project.After! );
        var version = session.ChangeVersion;
        var placement = ProjectBibliographySettings.Placement;
        if ( revision.Documents.LastOrDefault( document => revision.CanEditSource( document.Path ) )?.Path is not { } last )
        {
            GlobalStatus.Text = ErrorText.BibliographyNeedsEditableDocument;
            return;
        }

        var intro = placement == BibliographyPlacement.EndOfBook ? ReferenceUiText.BibliographyIntroEndOfBook : ReferenceUiText.BibliographyIntroOwnDocument;
        if ( await AskBibliographyAsync( style => UiText.Format( intro, style, last ), work, Current ) is not { } bibliography )
            return;
        if ( !Current() )
        {
            GlobalStatus.Text = ReferenceUiText.BibliographyContextChanged;
            return;
        }

        var path = await session.PlaceBibliographyAsync( bibliography, placement, work.Token );
        await RefreshAfterDraftEditAsync();
        UpdateContentCommands();
        GlobalStatus.Text = UiText.Format( ReferenceUiText.BibliographyPlaced, bibliography.Entries.Length, path );
        return;

        bool Current() => work.IsCurrent && !_closed && ReferenceEquals( Session, session ) && ReferenceEquals( session.Project.Citations, library ) &&
            session.ChangeVersion == version;
    } );

    /// <summary>
    /// Previews the bibliography of the cited records in the project style with the saved heading and asks to insert it; returns it with
    /// the heading the reader confirmed, or null when the book already holds one, the reader cancelled or the work is no longer current.
    /// <paramref name="intro"/> describes where it goes for the title of the style.
    /// </summary>
    private async Task<GeneratedBibliography?> AskBibliographyAsync( Func<string, string> intro, LatestOperation.Ticket work, Func<bool> current, string? caretDocument = null )
    {
        var library = Session.Project.Citations;
        var revision = Session.Project.After!;
        var settings = ProjectBibliographySettings;
        // The project style comes from the one style seam; a saved style that cannot be resolved refuses with its reason.
        var choice = await Task.Run( () => CitationStyles.Choice( library, work.Token ), work.Token );
        if ( !current() )
            return null;
        var ( scope, existing ) = caretDocument is null ? await Session.InspectBibliographyPlacementAsync( work.Token ) :
            await Task.Run( () => ( CitationScope.Collect( library, revision, work.Token ), BibliographyGeneration.GeneratedIn( revision, work.Token ) ), work.Token );
        if ( !current() )
            return null;
        if ( existing is null && caretDocument is not null )
        {
            existing = await Session.FindBibliographyInDraftsAsync( caretDocument, work.Token );
        }
        if ( !current() )
            return null;
        if ( existing is not null )
        {
            GlobalStatus.Text = ErrorText.Format( ErrorText.BibliographyAlreadyGenerated, existing );
            return null;
        }

        var preview = await Task.Run( () => BibliographyGeneration.Prepare( scope, choice, settings.Heading, settings.HeadingLevel, work.Token ), work.Token );
        if ( !current() )
            return null;
        var dialog = new BibliographyDialog( preview, intro( choice.Option.Title ), scope.Occurrences.Length );
        return await dialog.ShowDialog<string?>( this ) is { } heading
            ? preview.WithHeading( heading )
            : null;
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

        var dialog = new BibliographySettingsDialog( saved, style.Option, style.Problem, library.Items );
        if ( await dialog.ShowDialog<BibliographySettings?>( this ) is not { } chosen || !Current() )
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
