namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    /// <summary>
    /// Chooses the project's citation style and locale with a preview of the book's citations in reading order. The choice changes only
    /// the project setting, as one Undo step; citation text in the book stays as it is until a refresh command applies a style.
    /// Cancelling, previewing and importing a style file change nothing.
    /// </summary>
    private Task ChooseCitationStyleAsync() => _sourceEdits.RunAsync( async work =>
    {
        var session = Session;
        var library = session.Project.Citations;
        var revision = session.Project.After!;
        var options = await Task.Run( () => CitationStyleOptions.Read( library, revision, work.Token ), work.Token );
        if ( !Current() || await _runtime.ReferenceDialogs.CitationStyleAsync( this, options ) is not { } chosen || !Current() )
            return;

        session.ChangeCitations( library, CitationStyleCatalog.Choose( library, chosen ) );
        GlobalStatus.Text = UiText.Format( ReferenceUiText.CitationStyleChanged, chosen.Option.Title );
        return;

        bool Current() => work.IsCurrent && !_closed && ReferenceEquals( Session, session );
    } );
}
