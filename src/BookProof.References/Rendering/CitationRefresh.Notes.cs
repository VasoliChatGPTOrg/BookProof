namespace Vipl.BookProof.References;

/// <summary>The edits Refresh (#394) plans for one generated citation: where it is, into or out of its footnote, and its note number.</summary>
public static partial class CitationRefresh
{
    /// <summary>
    /// Plans the rewrite of a generated citation in its document and the change the preview lists: its rendering where it is, or its
    /// move into a new footnote placed at <paramref name="noteInsertion"/>, or out of its footnote to the place of its note reference.
    /// </summary>
    private static CitationRefreshChange Rewritten( GeneratedSpan span, Rewrite rewrite, RefreshedDocument document, List<TextChange> rewritten, Func<int> noteInsertion,
        Lazy<Func<string, string>> ids )
    {
        var ( anchor, element, xhtml ) = ( span.Anchor, span.Element, span.Rendering.Xhtml );
        CitationRefreshTarget target;
        switch ( rewrite )
        {
            case Rewrite.IntoNote:
                var ( referenceId, noteId ) = CitationNotes.NewIds( ids.Value );
                document.Edits.Add( ( element.Start, element.End - element.Start, CitationNotes.ReferenceMarkup( referenceId, noteId, span.Label ) ) );
                document.Edits.Add( ( noteInsertion(), 0, CitationNotes.NoteMarkup( noteId, referenceId, anchor.ElementId, xhtml ) ) );
                rewritten.Add( new( span.Citation, element, span.Text.Length, span.Label.Length - span.Text.Length ) );
                target = CitationRefreshTarget.MovedIntoNote;
                break;
            case Rewrite.IntoText:
                var note = span.Note!;
                var label = document.Text( note.Reference );
                document.Edits.Add( ( note.Reference.Start, note.Reference.End - note.Reference.Start, CitationNotes.InlineMarkup( anchor.ElementId, xhtml ) ) );
                document.Edits.Add( ( note.Note.Start, note.Note.End - note.Note.Start, "" ) );
                rewritten.Add( new( span.Citation, note.Reference, label.Length, span.RenderedText.Length - label.Length ) );
                target = CitationRefreshTarget.MovedIntoText;
                break;
            case Rewrite.InPlace:
            default:
                document.Edits.Add( ( element.OpenEnd, element.CloseStart - element.OpenEnd, xhtml ) );
                rewritten.Add( new( span.Citation, element, span.Text.Length, span.RenderedText.Length - span.Text.Length ) );
                target = CitationRefreshTarget.Citation;
                break;
        }
        return new( target, anchor.Path, anchor.ElementId, span.Position, span.Text, span.RenderedText );
    }

    /// <summary>Plans the new label of a generated citation's note reference, its note number in reading order.</summary>
    private static CitationRefreshChange Renumbered( GeneratedSpan span, RefreshedDocument document, List<TextChange> rewritten )
    {
        var reference = span.Note!.Reference;
        var label = document.Text( reference );
        document.Edits.Add( ( reference.OpenEnd, reference.CloseStart - reference.OpenEnd, span.Label ) );
        rewritten.Add( new( span.Citation, reference, label.Length, span.Label.Length - label.Length ) );
        return new( CitationRefreshTarget.NoteNumber, span.Anchor.Path, span.Anchor.ElementId, span.Position, label, span.Label );
    }

    /// <summary>
    /// Where the footnote of a citation moved into a note goes: before the footnote of the next generated citation in reading order that
    /// is in one in the same document, as Add citation (#388) places it, otherwise at the end of the body.
    /// </summary>
    private static int NoteInsertion( GeneratedSpan span, RefreshedDocument document, CitationReadingOrder order, CitationNote?[] notes )
    {
        var following = Enumerable.Range( span.Position, order.Citations.Length - span.Position )
            .Where( index => order.Citations[ index ].Occurrence.Anchor.Path == document.Path )
            .Select( index => notes[ index ] )
            .FirstOrDefault( note => note is not null );
        return CitationNotes.Insertion( document.Elements, following );
    }
}
