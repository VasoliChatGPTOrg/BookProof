using Vipl.BookProof.App.Dialogs.References;

namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private const string InsertBibliographyCommand = "insert-bibliography";

    private string? InsertBibliographyUnavailable() => ContentEditingUnavailable() ?? ( Session.Project.Citations.Occurrences.IsEmpty ? UiText.NoLinkedCitations : null );

    /// <summary>
    /// Inserts the bibliography of the records the book cites, in the project style and order, at the caret of the editable revision
    /// document as one undoable draft edit. The book holds one generated bibliography; the original book, the citation library and
    /// citation text are not changed, and a document or caret that changed while the dialog was open leaves the draft as it is.
    /// </summary>
    private Task InsertBibliographyAsync() => RunContentDialogAsync( InsertBibliographyCommand,
        async ( context, work ) =>
    {
        var library = Session.Project.Citations;
        var revision = Session.Project.After!;
        // The project style comes from the one style seam; a saved style that cannot be resolved refuses with its reason.
        var ( choice, scope, existing ) = await Task.Run( () => ( CitationStyles.Choice( library, work.Token ), CitationScope.Collect( library, revision, work.Token ),
            BibliographyGeneration.GeneratedIn( revision ) ), work.Token ).ConfigureAwait(false);
        if ( !Current() )
            return;
        if ( existing is not null )
        {
            GlobalStatus.Text = Vipl.BookProof.Core.Localization.ErrorText.Format( Vipl.BookProof.Core.Localization.ErrorText.BibliographyAlreadyGenerated, existing );
            return;
        }

        var preview = await Task.Run( () => BibliographyGeneration.Prepare( scope, choice, UiText.BibliographyDefaultHeading, work.Token ), work.Token ).ConfigureAwait(false);
        if ( !Current() )
            return;
        var dialog = new BibliographyDialog( preview, choice.Option.Title, context.Selection.Source.Buffer.Path, scope.Occurrences.Length );
        if ( await dialog.ShowDialog<string?>( this ).ConfigureAwait(false) is not { } heading )
            return;
        if ( !Current() )
        {
            GlobalStatus.Text = UiText.BibliographyContextChanged;
            return;
        }

        var bibliography = BibliographyGeneration.Prepare( scope, choice, heading, work.Token );
        await TransformContentAsync( context.Selection,
            ( source, anchor, active, ct ) => BibliographyGeneration.Insert( source, anchor, active, bibliography, ct ),
            UiText.Format( UiText.BibliographyInserted, bibliography.Entries.Length ),
            Current ).ConfigureAwait(false);
        return;

        bool Current() => work.IsCurrent && CurrentContentDialog( context );
    } );
}
