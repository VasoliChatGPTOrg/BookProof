using Vipl.BookProof.References.Localization;

namespace Vipl.BookProof.References;

/// <summary>Where a new citation goes relative to the reader's selection.</summary>
public enum CitationPlacement
{
    /// <summary>At the caret; selected text stays as it is and the citation goes where the caret is.</summary>
    AtCaret,

    /// <summary>In place of the selected text, which the reader explicitly chose to replace.</summary>
    ReplaceSelection
}

/// <summary>A citation's rendering as it will be inserted: a safe XHTML phrasing fragment, its text and the processor's findings.</summary>
public sealed record CitationPreview( string Xhtml, string Text, ImmutableArray<CslFinding> Findings );

/// <summary>The edited source, the selection after the edit and the library with the new citation.</summary>
internal sealed record CitationInsertionPlan( string Source, SourceStructureResult Result, CitationLibrary Library );

/// <summary>
/// The footnote a citation in a note style goes into (#394): the IDs of its note reference and note, and where in the source, before the
/// edit, the note is inserted.
/// </summary>
internal sealed record CitationNoteInsertion( string ReferenceId, string NoteId, int Offset );

/// <summary>
/// A citation whose anchor element encloses the caret, with the caret and selection as offsets in that element's DOM text; inserting
/// before its text shifts its anchor.
/// </summary>
internal sealed record EnclosingCitation( int Index, CitationOccurrence Occurrence, int CaretOffset, int SelectionStart, int SelectionEnd )
{
    private int TextEnd => Occurrence.Anchor.Start + Occurrence.Anchor.Text.Length;

    internal bool HoldsCaret => Occurrence.Ownership == CitationOwnership.Generated || Occurrence.Anchor.Start < CaretOffset && CaretOffset < TextEnd;

    internal bool OverlapsSelection => SelectionStart < TextEnd && Occurrence.Anchor.Start < SelectionEnd;
}

/// <summary>
/// A new citation at the caret or selection of one revision XHTML resource, prepared off the UI thread from the source and library it
/// was read from. It renders the cluster with the citations before and after it in reading order, so positions, year suffixes and
/// citation numbers match the book, in the project style and locale (#392), exactly as Refresh (#394) renders it afterwards;
/// previewing changes nothing.
/// </summary>
public sealed class CitationInsertionContext
{
    private readonly CitationLibrary _library;
    private readonly CitationStyleChoice _choice;
    private readonly ImmutableArray<CitationOccurrence> _before;
    private readonly ImmutableArray<CitationOccurrence> _after;
    private readonly ImmutableArray<EnclosingCitation> _enclosing;
    private readonly string _source;
    private readonly int _anchor;
    private readonly int _caret;
    private readonly string _newId;
    private readonly CitationNoteInsertion? _note;

    internal CitationInsertionContext( CitationLibrary library,
        CitationStyleChoice choice,
        string path,
        string source,
        int anchor,
        int caret,
        string language,
        string? replaceRefusal,
        CitationPlacementOrder placed,
        ImmutableArray<EnclosingCitation> enclosing,
        string newId,
        CitationNoteInsertion? note,
        int leftOut )
    {
        _library = library;
        _choice = choice;
        _source = source;
        _anchor = anchor;
        _caret = caret;
        _before = placed.Before;
        _after = placed.After;
        _enclosing = enclosing;
        _newId = newId;
        _note = note;
        Path = path;
        Language = language;
        ReplaceRefusal = replaceRefusal;
        LeftOut = leftOut;
        SelectedText = CitationLinks.Visible( source, Math.Min( anchor, caret ), Math.Max( anchor, caret ) );
    }

    public string Path { get; }

    /// <summary>
    /// The language the citation renders in (#388): the saved project locale, else the language inherited at the caret, the book's,
    /// the style's default or en-US.
    /// </summary>
    public string Language { get; }

    /// <summary>The selected text, empty at a caret.</summary>
    public string SelectedText { get; }

    /// <summary>Why the selection cannot be replaced, or null when it can (never null at a caret).</summary>
    public string? ReplaceRefusal { get; }

    public IReadOnlyList<BibliographicItem> Records => _library.Items;

    /// <summary>The book's citations left out of the reading order, so they neither number nor position this one.</summary>
    public int LeftOut { get; }

    /// <summary>The cluster as it renders at this position; an empty or unknown cluster is refused.</summary>
    public CitationPreview Preview( ImmutableArray<CitationItem> items, CancellationToken ct = default ) => Render( Guid.Empty, items, ct );

    /// <summary>
    /// The source with the rendered citation and the library with its occurrence and every enclosing anchor it shifts. In a note style the
    /// caret receives a note reference numbered as the citation's note and the citation goes into a new footnote (#394), unless the caret
    /// is already in the text of a note.
    /// </summary>
    internal CitationInsertionPlan Apply( CitationPlacement placement, ImmutableArray<CitationItem> items, ValidationProfile profile, CancellationToken ct )
    {
        if ( !profile.AllowedElements.Contains( HtmlTags.Span ) || !profile.AllowedAttributes.Contains( MarkupAttributes.Id ) )
        {
            throw new InvalidDataException( ReferenceUiText.ActiveProfileDisallowsCitation );
        }
        if ( _note is not null && !CitationNotes.Allows( profile ) )
        {
            throw new InvalidDataException( ReferenceUiText.ActiveProfileDisallowsCitationNote );
        }
        var replace = placement == CitationPlacement.ReplaceSelection;
        if ( replace && ReplaceRefusal is not null )
        {
            throw new InvalidDataException( ReplaceRefusal );
        }

        var id = Guid.NewGuid();
        var rendered = Render( id, items, ct );
        var inline = CitationNotes.InlineMarkup( _newId, rendered.Xhtml );
        var text = CitationLinks.Visible( inline, 0, inline.Length );
        var markup = _note is null ? inline : CitationNotes.ReferenceMarkup( _note.ReferenceId, _note.NoteId, CitationNotes.Label( _before.Length + 1 ) );
        var shown = CitationLinks.Visible( markup, 0, markup.Length );
        var ( start, end ) = ( Math.Min( _anchor, _caret ), Math.Max( _anchor, _caret ) );
        var at = replace ? start : _caret;
        var removedSource = replace ? end - start : 0;
        var updated = SourceText.ApplyEdits( _source, [ ( at, removedSource, markup ) ], ct );
        var result = replace || _anchor == _caret ? new SourceStructureResult( updated, at + markup.Length, at + markup.Length )
            : _caret < _anchor ? new( updated, _anchor + markup.Length, _caret + markup.Length )
            : new SourceStructureResult( updated, _anchor, _caret );
        if ( _note is not null )
        {
            result = WithNote( result, _note.Offset < at ? _note.Offset : _note.Offset + markup.Length - removedSource, rendered.Xhtml, ct );
        }

        var occurrences = _library.Occurrences.ToBuilder();
        foreach ( var enclosing in _enclosing )
        {
            var ( from, removed ) = replace ? ( enclosing.SelectionStart, enclosing.SelectionEnd - enclosing.SelectionStart ) : ( enclosing.CaretOffset, 0 );
            if ( from + removed > enclosing.Occurrence.Anchor.Start )
                continue;
            occurrences[ enclosing.Index ] = enclosing.Occurrence with
            {
                Anchor = enclosing.Occurrence.Anchor with
                {
                    Start = enclosing.Occurrence.Anchor.Start + shown.Length - removed
                }
            };
        }
        occurrences.Add( new( id, CitationOwnership.Generated, new( Path, _newId, text ), items ) );
        return new( result.Text, result, _library with
        {
            Occurrences = occurrences.ToImmutable()
        } );
    }

    /// <summary>The edited source with the citation's footnote inserted at <paramref name="offset"/>, and the selection moved past it when it follows.</summary>
    private SourceStructureResult WithNote( SourceStructureResult result, int offset, string xhtml, CancellationToken ct )
    {
        var note = CitationNotes.NoteMarkup( _note!.NoteId, _note.ReferenceId, _newId, xhtml );
        return new( SourceText.ApplyEdits( result.Text, [ ( offset, 0, note ) ], ct ), Shift( result.Anchor ), Shift( result.Active ) );

        int Shift( int position ) => position > offset ? position + note.Length : position;
    }

    private CitationPreview Render( Guid id, ImmutableArray<CitationItem> items, CancellationToken ct )
    {
        var records = _library.Items.ToDictionary( record => record.Key );
        if ( items.IsDefaultOrEmpty || items.Any( item => !item.HasValidLocator || !records.ContainsKey( item.Key ) ) ||
            items.DistinctBy( item => item.Key ).Count() != items.Length )
        {
            throw new InvalidDataException( ReferencesErrors.ChooseABibliographicRecord );
        }

        // Issue #388 (saved project style and locale; refresh finds nothing to change): the new cluster renders in the scope a refresh
        // reads after the insertion, the book's citations in reading order with it in its place, so numbers, disambiguation and terms match.
        var occurrence = new CitationOccurrence( id, CitationOwnership.Generated, new( Path, _newId, "" ), items );
        var rendering = CitationScope.Of( _library, [ .. _before, occurrence, .. _after ], 0 ).Render( _choice, Language, ct );
        var clusterId = id.ToString( "D" );
        var citation = rendering.Citations.Single( entry => entry.ClusterId == clusterId );
        return string.IsNullOrWhiteSpace( citation.Text )
            ? throw new InvalidDataException( ReferenceUiText.CitationRendersNoText )
            : new( citation.Xhtml, citation.Text, rendering.Findings );
    }
}

/// <summary>Prepares a citation generated from library records at the actual caret or selection of a revision XHTML resource.</summary>
public static class CitationInsertion
{
    /// <summary>
    /// Reads the insertion point: the caret must lie between tags inside a phrasing parent of the body, outside links and outside the
    /// text of another citation, in a document of the reading order. The citations already in the book are placed before or after it
    /// in their <see cref="CitationReadingOrder"/>. The citation renders in the library's project style and locale; a saved style this
    /// BookProof cannot resolve is refused.
    /// </summary>
    public static CitationInsertionContext Describe( CitationLibrary library, Book revision, string path, string source, int anchor, int active,
        CancellationToken ct = default )
    {
        ArgumentNullException.ThrowIfNull( library );
        ArgumentNullException.ThrowIfNull( revision );
        var choice = CitationStyles.Choice( library, ct );
        var elements = SourceStructure.ReadRange( source, anchor, active, ct );
        SourceTextRuns.CheckBoundary( source, active );
        var parent = ContentParent( elements, active, active );
        if ( parent is null || elements.Any( element => CitationLinks.InsideTag( element, active ) || element.Local == HtmlTags.Anchor && element.OpenEnd <= active && active <= element.CloseStart ) )
        {
            throw new InvalidDataException( ReferenceUiText.CitationCaretRequired );
        }

        if ( !CitationReadingOrder.InReadingOrder( revision, path ) )
        {
            throw new InvalidDataException( ReferenceUiText.CitationOutsideReadingOrder );
        }

        var ( start, end ) = ( Math.Min( anchor, active ), Math.Max( anchor, active ) );
        var order = CitationReadingOrder.Of( library, revision, ct );
        var placed = order.Place( revision, path, source, elements, active, ct );
        var enclosing = placed.Enclosing
            .Select( entry => new EnclosingCitation( entry.Index,
                entry.Occurrence,
                TextOffset( entry, active ),
                TextOffset( entry, start ),
                TextOffset( entry, end ) ) )
            .ToImmutableArray();
        if ( enclosing.Any( entry => entry.HoldsCaret ) )
        {
            throw new InvalidDataException( ReferenceUiText.CitationInsideCitation );
        }

        var language = choice.LanguageIn( parent, revision );
        var refusal = start == end ? null : ReplaceRefusal( source, elements, start, end, enclosing );
        var ids = CitationLinks.ElementIds( revision, elements );
        var newId = CitationLinks.NewElementId( ids );
        var note = choice.Option.Style.IsNoteStyle && !CitationNotes.InNote( elements, active ) ? NoteInsertion( path, elements, placed, ids ) : null;
        return new( library, choice, path, source, anchor, active, language, refusal, placed, enclosing, newId, note, order.LeftOut );

        int TextOffset( AnchoredCitation entry, int offset ) =>
            CitationLinks.Visible( source, entry.ContentStart, Math.Clamp( offset, entry.ContentStart, entry.ContentEnd ) ).Length;
    }

    /// <summary>
    /// The footnote of a citation in a note style (#394), placed before the note of the first generated note citation after the caret in
    /// this document, so the notes stay in reading order, or else at the end of the body.
    /// </summary>
    private static CitationNoteInsertion NoteInsertion( string path, SourceElement[] elements, CitationPlacementOrder placed, Func<string, string> ids )
    {
        var following = placed.After
            .Where( occurrence => occurrence.Ownership == CitationOwnership.Generated && occurrence.Anchor.Path == path )
            .Select( occurrence => elements.FirstOrDefault( element => element.Id == occurrence.Anchor.ElementId ) )
            .OfType<SourceElement>()
            .Select( element => CitationNotes.Of( elements, element ) )
            .FirstOrDefault( note => note is not null );
        var ( referenceId, noteId ) = CitationNotes.NewIds( ids );
        return new( referenceId, noteId, CitationNotes.Insertion( elements, following ) );
    }

    /// <summary>The innermost body element whose content holds the range, when it accepts phrasing content.</summary>
    private static SourceElement? ContentParent( SourceElement[] elements, int start, int end ) => elements
            .Where( element => !element.Empty && element.OpenEnd <= start && end <= element.CloseStart )
            .MaxBy( element => element.Depth ) is { Namespace: XmlNamespaces.Xhtml } parent && HtmlGrammar.PhrasingParents.Contains( parent.Local ) &&
        ( parent.InBody || parent.Local == HtmlTags.Body ) ? parent : null;

    /// <summary>A selection can be replaced when it lies in one phrasing parent and holds only whole inline elements without IDs and no citation text.</summary>
    private static string? ReplaceRefusal( string source, SourceElement[] elements, int start, int end, ImmutableArray<EnclosingCitation> enclosing )
    {
        if ( SourceTextRuns.SplitsEntity( source, start ) || SourceTextRuns.SplitsEntity( source, end ) || ContentParent( elements, start, end ) is null )
            return ReferenceUiText.CitationReplacementRefused;
        var selected = elements.Where( element => element.Start < end && element.End > start && !( element.OpenEnd <= start && end <= element.CloseStart ) );
        return selected.Any( element => element.Start < start || element.End > end || element.Id is not null || !HtmlGrammar.Phrasing.Contains( element.Local ) ) ||
            enclosing.Any( entry => entry.OverlapsSelection )
                ? ReferenceUiText.CitationReplacementRefused
                : null;
    }
}
