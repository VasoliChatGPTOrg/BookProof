namespace Vipl.BookProof.Navigation;

/// <summary>Resolves a raw or rendered Find or Search Everywhere result without a dependency on either editor.</summary>
public sealed class SearchMatchNavigation( Func<EditingSession?> current, Func<DocumentLocation, Func<bool>, Task> open )
{
    public async Task<string?> OpenAsync( SourceSearchMatch hit, IReadOnlyDictionary<BookSide, Book>? searchedBooks,
        Action<SourceSearchMatch> selectCode, Action<SourceBuffer, DocumentSelection, DocumentViewState> selectRendered )
    {
        if ( current() is not { } session )
            return null;
        var side = hit.Document.Side;
        var path = hit.Document.Path;
        var book = session.BookFor( side );
        if ( book is null || !book.Resources.ContainsKey( path ) ||
            ( hit.Selection is not null || searchedBooks is not null ) && !ReferenceEquals( searchedBooks?.GetValueOrDefault( side ), book ) )
        {
            return hit.Selection is null
                ? NavigationText.TheSourceChangedSinceThisSearchRunFindAgain
                : NavigationText.TheBookChangedSinceRenderedSearchRunFindAgain;
        }
        var buffer = session.Open( side, path );
        if ( buffer.Draft != hit.Document.Source )
            return NavigationText.TheSourceChangedSinceThisSearchRunFindAgain;

        var state = session.Workspace;
        var view = state.ViewFor( side, path );
        if ( hit.Selection is not { } selection )
        {
            view.Editor = EditorView.Code;
            await open( new( side, path )
            {
                SourceOffset = hit.Offset
            }, Current );
            if ( !Current() )
                return null;
            selectCode( hit );
            return ControlsText.Format( NavigationText.SourceMatch, side, path, hit.Line, hit.Column );
        }

        if ( view.Editor is null )
        {
            var previous = state.ActiveResources.GetValueOrDefault( side );
            var prior = previous is null ? null : state.ViewFor( side, previous );
            view.Editor = prior?.Editor ?? ( state.ActiveSide == side ? state.Editor : EditorView.Design );
            view.ActiveSubview = prior?.ActiveSubview ?? EditorView.Design;
        }
        var renderer = view.Editor switch
        {
            EditorView.Code => EditorView.Code,
            EditorView.Design => EditorView.Design,
            _ => view.ActiveSubview
        };
        await open( selection.Anchor, Current );
        if ( !Current() )
            return null;
        view.Selection = selection;
        view.Position = selection.Active;
        view.SelectionStart = hit.Offset;
        view.SelectionEnd = hit.Offset + hit.Length;
        view.ActiveSubview = renderer;
        selectRendered( buffer, selection, view );
        return ControlsText.Format( NavigationText.RenderedTextMatchSource, side, path, view.Editor, hit.Line, hit.Column );

        bool Current() => ReferenceEquals( current(), session ) && ReferenceEquals( book, session.BookFor( side ) ) &&
            ReferenceEquals( session.FindBuffer( side, path ), buffer ) && buffer.Draft == hit.Document.Source;
    }
}
