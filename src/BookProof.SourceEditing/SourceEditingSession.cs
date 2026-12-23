namespace Vipl.BookProof.SourceEditing;

public enum SourceGrammar
{
    PlainText, Xml, Xhtml, Css
}

public readonly record struct SourceFolds( bool Current, bool HasRegions, string? Error );

public sealed class SourceEditingSession : ISessionParticipant<EditingSession>
{
    private LatestOperation.Ticket _typing;

    internal EditingSession? Editing { get; private set; }

    private ( Book Book, long Revision, BookResource Resource )? _active;

    void ISessionParticipant<EditingSession>.Activate( EditingSession session ) => Editing = session;

    void ISessionParticipant<EditingSession>.OnChanged() => _active = null;

    public void Dispose()
    {
        CancelTyping();
        _active = null;
        Editing = null;
    }

    /// <summary>Only the current typing request can be retired by the preference. A later manual completion has a different ticket.</summary>
    public void TrackTyping( LatestOperation.Ticket request ) => _typing = request;

    internal void CancelTyping()
    {
        var previous = _typing;
        _typing = default;
        previous.Dispose();
    }

    internal static bool HasMarkupEditor( EditingSession session, Func<BookSide, string, bool> hasEditor ) =>
        session.Workspace is { ActivePath: { } path } state && ShowsCode( state, BookSide.Revision, path ) && RevisionXhtml( session ) && hasEditor( BookSide.Revision, path );

    /// <summary>Whether a document shows its Code where the reader works: in the pane, or beside it (#623).</summary>
    private static bool ShowsCode( WorkspaceState state, BookSide side, string path ) => state.Editor != EditorView.Design || state.ViewBeside( side, path ) is not null;

    internal static bool RevisionXhtml( EditingSession session ) => session.Workspace.ActiveSide == BookSide.Revision &&
        session.Project.After?.FindDocument( session.Workspace.ActivePath ) is not null;

    // A palette refresh checks nine commands. Resolve the spine position and media type once for the active resource.
    private BookResource? ActiveResource( Book? book, string path )
    {
        if ( book is null )
            return null;
        var revision = book.Resources.Revision;
        if ( _active is { } current && ReferenceEquals( current.Book, book ) && current.Revision == revision && current.Resource.Path == path )
            return current.Resource;
        if ( book.FindResource( path ) is not { IsText: true } resource )
            return null;
        _active = ( book, revision, resource );
        return resource;
    }

    public static SourceGrammar GrammarFor( BookResource resource ) => resource.Group == ResourceGroup.Styles ? SourceGrammar.Css :
        resource.IsContent ? SourceGrammar.Xhtml :
        resource.MediaType.EndsWith( "/xml", StringComparison.OrdinalIgnoreCase ) ||
        resource.MediaType.EndsWith( "+xml", StringComparison.OrdinalIgnoreCase ) ? SourceGrammar.Xml : SourceGrammar.PlainText;

    internal string? Unavailable( SourceCommand command, Func<BookSide, string, bool> hasEditor, Func<SourceFolds?> folds, Func<string, string> text )
    {
        if ( Editing is not { } session )
            return text( "WorkspaceNotIncluded" );
        var state = session.Workspace;
        var side = state.ActiveSide;
        if ( state.ActivePath is not { } path || !ShowsCode( state, side, path ) || !hasEditor( side, path ) ||
            ActiveResource( session.BookFor( side ), path ) is not { } resource )
            return text( "UseCodeOrSplitInATextualBookResource" );
        if ( command.ChangesFolds )
            return FoldingUnavailable( folds(), text );
        var grammar = GrammarFor( resource );
        return command.Action switch
        {
            SourceAction.MatchTag when grammar is not ( SourceGrammar.Xml or SourceGrammar.Xhtml ) => text( "MatchingTagsRequiresXMLOrXHTMLSource" ),
            SourceAction.MatchBracket when grammar == SourceGrammar.PlainText => text( "MatchingTagsRequiresXMLOrXHTMLSource" ),
            SourceAction.Replace when !session.CanEditSource( side, path ) => text( "ThisSourceIsReadOnlyUseFindToInspect" ),
            _ => null
        };
    }

    private static string? FoldingUnavailable( SourceFolds? folds, Func<string, string> text ) => folds switch
    {
        null => text( "EnableFoldingInCodeAndSplitPreferencesForThis" ),
        { Error: { } error } => error,
        { Current: false } => text( "SourceFoldingIsRefreshingRetryShortly" ),
        { HasRegions: false } => text( "ThisSourceHasNoCompleteMultilineFoldableRegions" ),
        _ => null
    };
}
