namespace Vipl.BookProof.App;

public sealed partial class StudioWindow
{
    private string? UnlinkCitationsUnavailable() => RevisionUnavailable() ?? ( Session.Project.Citations.Occurrences.IsEmpty ? UiText.NoLinkedCitations : null );

    /// <summary>
    /// Removes citation associations in the scope the reader previews and confirms, keeping the book's text, IDs and library records.
    /// Without an editable selection only the whole book is offered; a pending or invalid draft stays as it is.
    /// </summary>
    private Task UnlinkCitationsAsync() => _sourceEdits.RunAsync( async work =>
    {
        if ( CommandRefused( "unlink-citations" ) )
            return;
        var session = Session;
        var library = session.Project.Citations;
        var revision = session.Project.After!;
        var input = ContentEditingUnavailable() is null ? PeekContentSelection() : null;
        var scopes = await Task.Run( () => ( input is null ? [ CitationUnlinkScope.Book ] : Enum.GetValues<CitationUnlinkScope>() )
                .ToDictionary( scope => scope,
                    scope => CitationUnlinking.Select( library,
                        revision,
                        scope,
                        input?.Source.Buffer.Path ?? "",
                        input?.Source.Text ?? "",
                        input?.Range.Anchor ?? 0,
                        input?.Range.Active ?? 0,
                        work.Token ) ),
            work.Token ).ConfigureAwait(false);
        if ( !Current() )
            return;

        var initial = scopes.First( scope => !scope.Value.IsEmpty ).Key;
        if ( await Dialogs.UnlinkCitationsAsync( this, scopes, initial ).ConfigureAwait(false) is not { } chosen || !Current() )
            return;

        var removed = scopes[ chosen ];
        session.ChangeCitations( library, CitationUnlinking.Without( library, removed ) );
        UpdateContentCommands();
        GlobalStatus.Text = UiText.Format( UiText.CitationsUnlinked, removed.Length );
        return;

        bool Current() => work.IsCurrent && ReferenceEquals( Session, session ) && ReferenceEquals( session.Project.Citations, library ) && !FileWriteInProgress;
    } );
}
