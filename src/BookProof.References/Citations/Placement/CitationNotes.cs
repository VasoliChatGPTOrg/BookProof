using System.Globalization;

namespace Vipl.BookProof.References;

/// <summary>
/// The footnote that holds a generated citation in a note style (#394): its note reference in the text, the <c>aside</c> footnote and
/// the paragraph whose only content is the citation's element.
/// </summary>
internal sealed record CitationNote( SourceElement Reference, SourceElement Note, SourceElement Paragraph );

/// <summary>
/// The one owner of how a generated citation lives in a footnote when the project style is a note style (#394), shared by Add citation
/// (#388) and Refresh. It follows the note markup that Insert footnote writes (<see cref="SourceFootnotes"/>): a note reference
/// <c>a</c> with <c>epub:type="noteref"</c> and <c>role="doc-noteref"</c> at the citation's place in the text, and an <c>aside</c> with
/// <c>epub:type="footnote"</c> and <c>role="doc-footnote"</c> in the same document holding a paragraph with the citation's element and a
/// backlink. The note carries no marker of its own: it is generated because the library records the element it holds as a generated
/// citation, so the published book holds only ordinary EPUB note markup. The reference's label is the citation's note number in reading order.
/// </summary>
internal static class CitationNotes
{
    private const string ReferenceIdStem = "bookproof-ref";
    private const string NoteIdStem = "bookproof-note";

    private static readonly string[] Elements = [ HtmlTags.Anchor, HtmlTags.Aside, HtmlTags.Paragraph, HtmlTags.Span ];

    private static readonly string[] Attributes = [ MarkupAttributes.Id, MarkupAttributes.Href, MarkupAttributes.EpubType, MarkupAttributes.Role, MarkupAttributes.XmlnsEpub ];

    /// <summary>The label of the note reference of the citation at this one-based position in reading order.</summary>
    internal static string Label( int position ) => position.ToString( CultureInfo.InvariantCulture );

    /// <summary>
    /// The generated note around a citation element: its parent is a paragraph whose parent is an <c>aside</c> footnote with an ID,
    /// which exactly one note reference outside it in the same document links to. Null when the element is not in such a note.
    /// </summary>
    internal static CitationNote? Of( IReadOnlyList<SourceElement> elements, SourceElement citation )
    {
        if ( Parent( elements, citation ) is not { Local: HtmlTags.Paragraph } paragraph ||
            Parent( elements, paragraph ) is not { Local: HtmlTags.Aside, IsNote: true, Id: { Length: > 0 } id } note )
            return null;

        var references = References( elements, id ).Where( candidate => !Inside( note, candidate ) ).Take( 2 ).ToArray();
        return references is [ { Local: HtmlTags.Anchor } reference ] ? new( reference, note, paragraph ) : null;
    }

    /// <summary>
    /// Where an element is read: at the note reference of the note that holds it, when that note has an ID and exactly one reference
    /// in the same document, otherwise where it is. <see cref="CitationReadingOrder"/> reads notes the same way.
    /// </summary>
    internal static SourceElement ReadAt( IReadOnlyList<SourceElement> elements, SourceElement element )
    {
        var note = elements
            .Where( candidate => candidate is { IsNote: true, Id.Length: > 0 } && Inside( candidate, element ) )
            .MaxBy( candidate => candidate.Depth );
        var references = note is null ? [] : References( elements, note.Id! ).Take( 2 ).ToArray();
        return references is [ var reference ] ? reference : element;
    }

    /// <summary>Whether the offset lies inside the content of a note, where a citation in a note style stays in the text of that note.</summary>
    internal static bool InNote( IEnumerable<SourceElement> elements, int offset ) =>
        elements.Any( element => element is { IsNote: true, Empty: false } && element.OpenEnd <= offset && offset <= element.CloseStart );

    /// <summary>
    /// Whether the note holds nothing but the citation: its paragraph with only the citation's text, and backlinks. Only such a note
    /// goes away when the citation returns into the text.
    /// </summary>
    internal static bool HoldsOnly( string source, IReadOnlyList<SourceElement> elements, CitationNote note, SourceElement citation )
    {
        var children = elements.Where( element => element.Depth == note.Note.Depth + 1 && Inside( note.Note, element ) ).ToArray();
        var outside = children.Aggregate( CitationLinks.Visible( source, note.Note.OpenEnd, note.Note.CloseStart ),
            ( text, child ) => text.Replace( CitationLinks.Visible( source, child.Start, child.End ), "", StringComparison.Ordinal ) );
        return children.All( child => child == note.Paragraph || child.IsNoteBacklink ) && string.IsNullOrWhiteSpace( outside ) &&
            CitationLinks.Visible( source, note.Paragraph.OpenEnd, note.Paragraph.CloseStart ) == CitationLinks.Visible( source, citation.OpenEnd, citation.CloseStart );
    }

    /// <summary>Whether the profile allows the note reference, the note, its paragraph, the citation element and their attributes.</summary>
    internal static bool Allows( ValidationProfile profile ) =>
        Elements.All( profile.AllowedElements.Contains ) && Attributes.All( profile.AllowedAttributes.Contains );

    /// <summary>New IDs for a note reference and its note that no ID of the book, the edited source or <paramref name="ids"/> uses.</summary>
    internal static ( string Reference, string Note ) NewIds( Func<string, string> ids ) => ( ids( ReferenceIdStem ), ids( NoteIdStem ) );

    /// <summary>The note reference that links the citation's place in the text to its note.</summary>
    internal static string ReferenceMarkup( string referenceId, string noteId, string label ) =>
        $"<{HtmlTags.Anchor} {MarkupAttributes.XmlnsEpub}=\"{XmlNamespaces.Epub}\" {MarkupAttributes.Id}=\"{referenceId}\" {MarkupAttributes.Href}=\"#{noteId}\" " +
        $"{MarkupAttributes.EpubType}=\"{NoteSemantics.Reference}\" {MarkupAttributes.Role}=\"{NoteSemantics.ReferenceRole}\">{label}</{HtmlTags.Anchor}>";

    /// <summary>The footnote with the citation's element holding its rendering, and the backlink to its reference.</summary>
    internal static string NoteMarkup( string noteId, string referenceId, string citationId, string xhtml ) =>
        $"<{HtmlTags.Aside} {MarkupAttributes.XmlnsEpub}=\"{XmlNamespaces.Epub}\" {MarkupAttributes.Id}=\"{noteId}\" {MarkupAttributes.EpubType}=\"{NoteSemantics.Footnote}\" " +
        $"{MarkupAttributes.Role}=\"{NoteSemantics.FootnoteRole}\"><{HtmlTags.Paragraph}>{InlineMarkup( citationId, xhtml )}</{HtmlTags.Paragraph}>" +
        $"<{HtmlTags.Anchor} {MarkupAttributes.Href}=\"#{referenceId}\" {MarkupAttributes.EpubType}=\"{NoteSemantics.Backlink}\" " +
        $"{MarkupAttributes.Role}=\"{NoteSemantics.BacklinkRole}\">{NoteSemantics.BacklinkLabel}</{HtmlTags.Anchor}></{HtmlTags.Aside}>";

    /// <summary>A generated citation in the text: its element with its rendering.</summary>
    internal static string InlineMarkup( string citationId, string xhtml ) => $"<{HtmlTags.Span} {MarkupAttributes.Id}=\"{citationId}\">{xhtml}</{HtmlTags.Span}>";

    /// <summary>
    /// Where a new note goes: before the note of the first generated note citation that follows it in the document, so the notes stay
    /// in reading order, otherwise at the end of the body.
    /// </summary>
    internal static int Insertion( IReadOnlyList<SourceElement> elements, CitationNote? following ) =>
        following?.Note.Start ?? elements.Single( element => element is { Local: HtmlTags.Body, Namespace: XmlNamespaces.Xhtml } ).CloseStart;

    private static IEnumerable<SourceElement> References( IReadOnlyList<SourceElement> elements, string noteId ) =>
        elements.Where( element => element.IsNoteReference && element.Attribute( MarkupAttributes.Href, "" ) is { } href && href.StartsWith( '#' ) &&
            Uri.UnescapeDataString( href[ 1 .. ] ) == noteId );

    private static SourceElement? Parent( IReadOnlyList<SourceElement> elements, SourceElement child ) =>
        elements.FirstOrDefault( element => element.Depth == child.Depth - 1 && Inside( element, child ) );

    /// <summary>Whether <paramref name="inner"/> lies inside the content of <paramref name="outer"/>.</summary>
    internal static bool Inside( SourceElement outer, SourceElement inner ) =>
        !outer.Empty && outer.Start != inner.Start && outer.OpenEnd <= inner.Start && inner.End <= outer.CloseStart;
}
