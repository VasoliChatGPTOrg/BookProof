using AngleSharp.Dom;

namespace Vipl.BookProof.Navigation;

/// <summary>Navigate note references with the active renderer's position model, independently of editing.</summary>
/// <param name="current">The session that is being read.</param>
/// <param name="source">The paragraphs of a document in its current revision.</param>
/// <param name="open">Opens a place while the request holds. The last argument says whether it goes to the top of the view, as the target of a link does.</param>
/// <param name="report">Tells the reader where a move led.</param>
public sealed class NoteNavigator( Func<EditingSession?> current, Func<SourceBuffer, DesignDocument> source,
    Func<DocumentLocation, Func<bool>, bool, Task> open, Action<string> report )
{
    private ( EditingSession Session, SourceBuffer Buffer, Book Book )? ActiveDocument() =>
        current() is { ActiveBuffer: { } buffer } session && session.BookFor( buffer.Side ) is { } book ? ( session, buffer, book ) : null;

    /// <summary>Follow an enclosing link or the first semantic return link of the selected note.</summary>
    public async Task FollowAsync( IElement? element, bool backlink, Func<string> missing )
    {
        if ( ActiveDocument() is not { } active )
            return;
        var ( session, buffer, book ) = active;
        IElement? anchor = null;
        for ( var candidate = element; candidate is not null && anchor is null; candidate = candidate.ParentElement )
        {
            if ( candidate.LocalName == HtmlTags.Anchor )
            {
                anchor = candidate;
            }
            else if ( backlink && NoteSemantics.IsNote( candidate.GetAttribute( MarkupAttributes.EpubType ), candidate.GetAttribute( MarkupAttributes.Role ) ) )
            {
                anchor = candidate.QuerySelectorAll( HtmlTags.Anchor ).FirstOrDefault( a =>
                    NoteSemantics.IsBacklink( a.GetAttribute( MarkupAttributes.EpubType ), a.GetAttribute( MarkupAttributes.Role ) ) );
            }
        }
        if ( anchor?.GetAttribute( MarkupAttributes.Href ) is not { } href )
        {
            report( missing() );
            return;
        }
        var target = SourceNavigation.Resolve( book, buffer.Path, href );
        await open( new DocumentLocation( buffer.Side, target.Path )
        {
            ElementId = target.Fragment
        },
            () => ReferenceEquals( current(), session ) && ReferenceEquals( session.BookFor( buffer.Side ), book ),
            true );
    }

    /// <summary>
    /// Moves to the next or previous note reference of the active book, in reading order across its documents. It reads the
    /// current DOM only and changes neither a draft nor the history.
    /// </summary>
    public async Task MoveAsync( bool forward )
    {
        if ( ActiveDocument() is not { } active )
            return;
        var ( session, buffer, book ) = active;
        var model = source( buffer );
        var view = session.Workspace.ViewFor( buffer.Side, buffer.Path );
        var here = NoteReferences( model.Blocks is [ var first, .. ] ? first.Owner : null )
            .Select( reference => ( Reference: reference, Offset: model.CurrentSourceOffset( reference ) ) )
            .Where( entry => entry.Offset is not null )
            .OrderBy( entry => entry.Offset )
            .ToArray();
        // After a move the reading position names the reference itself; otherwise the caret or selection decides.
        var reached = here.FirstOrDefault( entry => view.Position?.ElementId is { Length: > 0 } id && entry.Reference.Id == id );
        var position = view.Selection?.Active ?? view.Position;
        var caret = reached.Reference is not null ? reached.Offset
            : position is null ? 0 : position.SourceOffset ?? model.SourceOffsetAtLocation( position ) ?? 0;
        var inDocument = forward
            ? here.FirstOrDefault( entry => entry.Offset > caret ).Reference
            : here.LastOrDefault( entry => entry.Offset < caret ).Reference;
        if ( inDocument is not null )
        {
            await GoToNoteAsync( session, book, buffer.Side, buffer.Path, inDocument );
            return;
        }

        var documents = book.Documents.Select( document => document.Path ).ToList();
        var index = documents.IndexOf( buffer.Path );
        var others = forward ? documents.Skip( index + 1 ) : documents.Take( Math.Max( index, 0 ) ).Reverse();
        foreach ( var path in others )
        {
            var references = NoteReferences( book.FindDocument( path )?.Dom ).ToArray();
            if ( ( forward ? references.FirstOrDefault() : references.LastOrDefault() ) is not { } reference )
                continue;
            await GoToNoteAsync( session, book, buffer.Side, path, reference );
            return;
        }
        report( forward ? NavigationText.NoNextNote : NavigationText.NoPreviousNote );
    }

    /// <summary>
    /// Opens a reference and reports its place among the book's references in reading order. Navigation does not wrap:
    /// the ends report that there is no further note. A reference whose note is not in the book is still reached and
    /// named as such.
    /// </summary>
    private async Task GoToNoteAsync( EditingSession session, Book book, BookSide side, string path, IElement reference )
    {
        var before = 0;
        var total = 0;
        foreach ( var document in book.Documents )
        {
            var ids = NoteReferences( document.Dom ).Select( candidate => candidate.Id ).ToList();
            if ( document.Path == path )
            {
                before = total + ids.IndexOf( reference.Id );
            }

            total += ids.Count;
        }

        var place = ControlsText.Format( NavigationText.NotePlace, before + 1, total );
        var message = NoteTargetExists( book, path, reference ) ? place : ControlsText.Format( ControlsText.TwoPartDetail, place, NavigationText.NoteTargetMissing );
        await open( NoteLocation( side, path, reference ), StillCurrent, false );
        if ( StillCurrent() )
        {
            report( message );
        }
        return;

        bool StillCurrent() => ReferenceEquals( current(), session ) && ReferenceEquals( session.BookFor( side ), book );
    }

    /// <summary>Whether the reference's link leads to an element of a document in the book.</summary>
    private static bool NoteTargetExists( Book book, string path, IElement reference )
    {
        var href = reference.GetAttribute( MarkupAttributes.Href ) ?? "";
        var mark = href.IndexOf( '#' );
        if ( mark < 0 || mark == href.Length - 1 || Book.IsRemote( href ) )
            return false;
        var target = mark == 0 ? path : Book.ResolvePath( path, href );
        return book.FindDocument( target )?.Dom.GetElementById( Uri.UnescapeDataString( href[ ( mark + 1 ) .. ] ) ) is not null;
    }

    /// <summary>Note references that can be navigated to; a reference without an identifier has no stable target.</summary>
    private static IEnumerable<IElement> NoteReferences( IDocument? document ) => document?.QuerySelectorAll( HtmlTags.Anchor )
        .Where( anchor => NoteSemantics.IsReference( anchor.GetAttribute( MarkupAttributes.EpubType ), anchor.GetAttribute( MarkupAttributes.Role ) ) && !string.IsNullOrEmpty( anchor.Id ) ) ?? [];

    private static DocumentLocation NoteLocation( BookSide side, string path, IElement reference ) => new( side, path )
    {
        ElementId = reference.Id
    };
}
