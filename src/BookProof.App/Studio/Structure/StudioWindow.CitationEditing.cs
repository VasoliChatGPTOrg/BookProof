namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private string? EditCitationUnavailable() => ContentEditingUnavailable() ?? ( Session.Project.Citations.Occurrences.IsEmpty ? ReferenceUiText.NoLinkedCitations : null );

    /// <summary>
    /// Edits the records, order and locators of the linked citation at the selection. The citation keeps its identity and anchor and the
    /// book's text does not change; unlinked text points to Link existing instead of a guessed citation.
    /// </summary>
    private Task EditCitationAsync() => RunContentDialogAsync( "edit-citation",
        async ( context, work ) =>
    {
        var library = Session.Project.Citations;
        var occurrence = await DescribeCitationAsync( context.Selection, work,
            ( revision, path, source, anchor, active, ct ) => CitationEditing.At( library, revision, path, source, anchor, active, ct ) );
        if ( !Current() )
            return;
        if ( occurrence is null )
        {
            GlobalStatus.Text = ReferenceUiText.SelectALinkedCitation;
            return;
        }

        if ( await _runtime.ReferenceDialogs.CitationEditAsync( this, occurrence, library.Items ) is not { Length: > 0 } items || !Current() )
            return;
        Session.ChangeCitations( library, CitationEditing.Replace( library, Session.Project.After!, occurrence.Id, [ .. items ] ) );
        UpdateContentCommands();
        GlobalStatus.Text = UiText.Format( ReferenceUiText.CitationEdited, occurrence.Anchor.Text, items.Length );
        return;

        bool Current() => work.IsCurrent && CurrentContentDialog( context ) && ReferenceEquals( Session.Project.Citations, library );
    } );
}
