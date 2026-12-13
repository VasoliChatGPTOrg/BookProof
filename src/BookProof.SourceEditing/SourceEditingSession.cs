using Vipl.BookProof.Core;
using Vipl.BookProof.Modules;

namespace Vipl.BookProof.SourceEditing;

public enum SourceGrammar
{
    PlainText, Xml, Xhtml, Css
}

public readonly record struct SourceFolds( bool Current, bool HasRegions, string? Error );

public sealed class SourceEditingSession : ISessionParticipant<EditingSession>
{
    internal EditingSession? Editing { get; private set; }

    private ( Book Book, long Revision, BookResource Resource )? _active;

    void ISessionParticipant<EditingSession>.Activate( EditingSession session ) => Editing = session;

    void ISessionParticipant<EditingSession>.OnChanged() => _active = null;

    public void Dispose()
    {
        _active = null;
        Editing = null;
    }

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
        if ( state.Editor == EditorView.Design || state.ActivePath is not { } path || !hasEditor( side, path ) ||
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
