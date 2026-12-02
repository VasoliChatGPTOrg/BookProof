using AngleSharp.Dom;

namespace BookProof.App;

public sealed partial class StudioWindow
{
    /// <summary>
    /// Moves to the next or previous note reference of the active book, in reading order across its documents. It reads the
    /// current DOM only and changes neither a draft nor the history.
    /// </summary>
    private async Task MoveToNoteAsync( bool forward )
    {
        if ( ActiveBuffer is not { } buffer || Session.BookFor( buffer.Side ) is not { } book )
            return;
        var model = SourceLocationModel( buffer );
        var view = State.ViewFor( buffer.Side, buffer.Path );
        var here = NoteReferences( model.Blocks.FirstOrDefault()?.Owner )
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
            await OpenExplorerLocationAsync( NoteLocation( buffer.Side, buffer.Path, inDocument ) );
            return;
        }

        var documents = book.Documents.Select( document => document.Path ).ToList();
        var index = documents.IndexOf( buffer.Path );
        var others = forward ? documents.Skip( index + 1 ) : documents.Take( Math.Max( index, 0 ) ).Reverse();
        foreach ( var path in others )
        {
            var references = NoteReferences( book.FindDocument( path )?.Dom ).ToArray();
            if ( ( forward ? references.FirstOrDefault() : references.LastOrDefault() ) is { } reference )
            {
                await OpenExplorerLocationAsync( NoteLocation( buffer.Side, path, reference ) );
                return;
            }
        }
        GlobalStatus.Text = forward ? UiText.NoNextNote : UiText.NoPreviousNote;
    }

    /// <summary>Note references that can be navigated to; a reference without an identifier has no stable target.</summary>
    private static IEnumerable<IElement> NoteReferences( IDocument? document ) => document?.QuerySelectorAll( HtmlTags.Anchor )
        .Where( anchor => NoteSemantics.IsReference( anchor.GetAttribute( MarkupAttributes.EpubType ), anchor.GetAttribute( MarkupAttributes.Role ) ) && !string.IsNullOrEmpty( anchor.Id ) ) ?? [];

    private static DocumentLocation NoteLocation( BookSide side, string path, IElement reference ) => new( side, path )
    {
        ElementId = reference.Id
    };

    private void RegisterNoteNavigation()
    {
        _commandRouter.Register( "next-note", () => MoveToNoteAsync( true ), BookViewUnavailable );
        _commandRouter.Register( "previous-note", () => MoveToNoteAsync( false ), BookViewUnavailable );
    }
}
