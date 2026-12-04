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

    internal static void Place( IDocument document )
    {
        foreach ( var reference in document.QuerySelectorAll( HtmlTags.Anchor + "[" + MarkupAttributes.Href + "^='#']" ).ToArray() )
        {
            if ( !NoteSemantics.IsReference( reference.GetAttribute( MarkupAttributes.EpubType ), reference.GetAttribute( MarkupAttributes.Role ) ) )
                continue;

            var id = Uri.UnescapeDataString( reference.GetAttribute( MarkupAttributes.Href )![ 1 .. ] );
            if ( document.GetElementById( id ) is not { } note || note.HasAttribute( FootnoteAttribute ) || note.Contains( reference ) || !IsFootnote( note ) )
                continue;

            note.SetAttribute( FootnoteAttribute, "" );
            reference.After( note );
        }
    }

    private static bool IsFootnote( IElement note ) =>
        NoteSemantics.HasType( note.GetAttribute( MarkupAttributes.EpubType ), NoteSemantics.Footnote ) || note.GetAttribute( MarkupAttributes.Role ) == NoteSemantics.FootnoteRole;
}
