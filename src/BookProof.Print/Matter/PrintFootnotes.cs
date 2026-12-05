using AngleSharp.Dom;

namespace Vipl.BookProof.Print;

/// <summary>
/// Places each footnote of a document on the page of its call: a note the document marks as a footnote moves to just
/// after the first reference to it in the same document and becomes a <c>float: footnote</c>, which the engine sets at
/// the foot of the page that reference lands on. The author's own reference and note numbers stay as they are, so the
/// engine adds none of its own. Endnotes and notes in other documents stay where the author put them.
/// </summary>
internal static class PrintFootnotes
{
    /// <summary>The attribute that marks a note the flow places at the foot of a page.</summary>
    internal const string FootnoteAttribute = "data-bookproof-footnote";

    /// <summary>The style the flow gives the notes it places: the engine's footnotes without the engine's own numbers.</summary>
    internal const string Style = "[" + FootnoteAttribute + "] { float: footnote } [" + FootnoteAttribute + "]::footnote-call { content: \"\" } ["
        + FootnoteAttribute + "]::footnote-marker { content: \"\" }";

    /// <summary>The class of the element that holds the footnotes moved behind a document or behind the book.</summary>
    internal const string CollectedClass = "bookproof-notes";

    /// <summary>The style of collected footnotes: set apart from the text they follow.</summary>
    internal const string CollectedStyle = "." + CollectedClass + " { margin-top: 2em }";

    /// <summary>Sets each footnote of a document at the foot of the page of its first call.</summary>
    internal static void Place( IDocument document )
    {
        foreach ( var ( reference, note ) in Called( document ) )
        {
            note.SetAttribute( FootnoteAttribute, "" );
            reference.After( note );
        }
    }

    /// <summary>
    /// Takes the footnotes of a document out of its text, in the order of their first calls (#460). Their IDs stay, so
    /// every call still leads to its note wherever the notes are then set.
    /// </summary>
    internal static List<IElement> Collect( IDocument document )
    {
        List<IElement> notes = [ .. Called( document ).Select( called => called.Note ) ];
        foreach ( var note in notes )
        {
            note.Remove();
        }

        return notes;
    }

    /// <summary>An element of the given document that holds collected footnotes in order.</summary>
    internal static IElement Collected( IDocument owner, IEnumerable<INode> notes )
    {
        var holder = owner.CreateElement( HtmlTags.Div );
        holder.ClassName = CollectedClass;
        foreach ( var note in notes )
        {
            holder.AppendChild( note );
        }

        return holder;
    }

    /// <summary>Each footnote a reference of the document calls, once, with its first call; a note that holds its own call is left alone.</summary>
    private static List<( IElement Reference, IElement Note )> Called( IDocument document )
    {
        List<( IElement, IElement )> called = [];
        var seen = new HashSet<IElement>();
        foreach ( var reference in document.QuerySelectorAll( HtmlTags.Anchor + "[" + MarkupAttributes.Href + "^='#']" ) )
        {
            if ( !NoteSemantics.IsReference( reference.GetAttribute( MarkupAttributes.EpubType ), reference.GetAttribute( MarkupAttributes.Role ) ) )
                continue;

            var id = Uri.UnescapeDataString( reference.GetAttribute( MarkupAttributes.Href )![ 1 .. ] );
            if ( document.GetElementById( id ) is { } note && !note.Contains( reference ) && IsFootnote( note ) && seen.Add( note ) )
            {
                called.Add( ( reference, note ) );
            }
        }

        return called;
    }

    private static bool IsFootnote( IElement note ) =>
        NoteSemantics.HasType( note.GetAttribute( MarkupAttributes.EpubType ), NoteSemantics.Footnote ) || note.GetAttribute( MarkupAttributes.Role ) == NoteSemantics.FootnoteRole;
}
