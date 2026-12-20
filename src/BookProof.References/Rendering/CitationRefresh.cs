namespace Vipl.BookProof.References;

/// <summary>What one refresh change rewrites.</summary>
public enum CitationRefreshTarget
{
    /// <summary>The text of a citation that Add citation generated.</summary>
    Citation = 1,

    /// <summary>An entry of the generated bibliography: changed or moved, added (nothing before) or removed (nothing after).</summary>
    BibliographyEntry,

    /// <summary>The language of the generated bibliography section.</summary>
    BibliographyLanguage,

    /// <summary>The label of the note reference of a generated citation in a footnote, which is its note number in reading order.</summary>
    NoteNumber,

    /// <summary>A generated citation in the text that a note style moves into a footnote linked from its place.</summary>
    MovedIntoNote,

    /// <summary>A generated citation in a footnote that an in-text style moves back to the place of its note reference.</summary>
    MovedIntoText,

    /// <summary>The heading of the generated bibliography, set to the text and level of the project's bibliography settings (#392).</summary>
    BibliographyHeading
}

/// <summary>Why Refresh leaves a citation or the bibliography as it is written in the book.</summary>
public enum CitationRefreshKeptReason
{
    /// <summary>Printed or OCR text linked to records; Refresh never rewrites it, and the style renders it differently.</summary>
    LinkedText = 1,

    /// <summary>A generated citation whose text was edited in the book after it was generated.</summary>
    ManualEdit,

    /// <summary>A generated citation inside the text of a linked citation, which rewriting it would change.</summary>
    InsideLinkedText,

    /// <summary>The style renders no text for it.</summary>
    RendersEmpty,

    /// <summary>The generated bibliography holds content other than its generated entries, which rewriting it would lose.</summary>
    BibliographyEdited,

    /// <summary>The footnote of a generated citation holds content besides the citation, which moving it into the text would lose.</summary>
    NoteEdited,

    /// <summary>
    /// The generated bibliography does not begin with a heading of plain text, so writing the saved heading (#392) would lose what
    /// the author put there.
    /// </summary>
    HeadingEdited
}

/// <summary>
/// One change a refresh makes: what it rewrites, where (the document, the element ID and the position, which is the reading order
/// number of a citation or the bibliography position of an entry) and the text before and after.
/// </summary>
public sealed record CitationRefreshChange( CitationRefreshTarget Target, string Path, string ElementId, int Position, string Before, string After );

/// <summary>A citation or bibliography that the refresh leaves as written, with why, its text and the text the style renders for it.</summary>
public sealed record CitationRefreshKept( CitationRefreshKeptReason Reason, string Path, string ElementId, string Text, string Rendered );

/// <summary>A revision document's source before and after the refresh.</summary>
internal sealed record CitationRefreshDocument( string Path, string Before, string After );

/// <summary>
/// A previewed refresh, bound to the library and the revision it was prepared from: the changes it shows, what it keeps as written,
/// and the document sources and library it commits. Preparing it changes nothing.
/// </summary>
public sealed class CitationRefreshPlan
{
    internal CitationRefreshPlan( CitationLibrary library, BookRevision revision, CitationStyleChoice choice, CslRendering rendering, int leftOut,
        ImmutableArray<CitationRefreshChange> changes, ImmutableArray<CitationRefreshKept> kept, ImmutableArray<CitationRefreshDocument> documents,
        CitationLibrary updated )
    {
        Library = library;
        Revision = revision;
        Style = choice.Option.Title;
        Language = rendering.Language;
        Findings = rendering.Findings;
        LeftOut = leftOut;
        Changes = changes;
        Kept = kept;
        Documents = documents;
        Updated = updated;
    }

    /// <summary>The title of the project style the refresh renders with.</summary>
    public string Style { get; }

    public string Language { get; }

    public ImmutableArray<CslFinding> Findings { get; }

    /// <summary>The library's citations the reading order leaves out, which the refresh neither renders nor counts.</summary>
    public int LeftOut { get; }

    /// <summary>The changes in reading order, then the bibliography's in its order.</summary>
    public ImmutableArray<CitationRefreshChange> Changes { get; }

    public ImmutableArray<CitationRefreshKept> Kept { get; }

    /// <summary>The revision documents the refresh rewrites.</summary>
    public IEnumerable<string> Paths => Documents.Select( document => document.Path );

    internal CitationLibrary Library { get; }

    internal BookRevision Revision { get; }

    internal ImmutableArray<CitationRefreshDocument> Documents { get; }

    internal CitationLibrary Updated { get; }

    /// <summary>Whether another plan commits the same sources and library, so a recomputed plan can confirm the previewed one.</summary>
    internal bool Commits( CitationRefreshPlan other ) => Documents.SequenceEqual( other.Documents ) && Updated.HasSameContent( other.Updated );
}

/// <summary>
/// The source of one revision document that a refresh reads, its elements in document order, and the edits planned for it. One
/// instance belongs to one preparation.
/// </summary>
internal sealed class RefreshedDocument( string path, string source, CancellationToken ct )
{
    internal string Path { get; } = path;

    internal string Source { get; } = source;

    internal SourceElement[] Elements => field ??= [ .. SourceXml.Read( Source, ct ).OrderBy( element => element.Start ) ];

    internal List<( int Start, int Length, string Text )> Edits { get; } = [];

    internal SourceElement? Element( string id ) => Elements.FirstOrDefault( element => element.Id == id );

    internal string Text( SourceElement element ) => element.Empty ? "" : CitationLinks.Visible( Source, element.OpenEnd, element.CloseStart );

    internal string Content( SourceElement element ) => element.Empty ? "" : Source[ element.OpenEnd .. element.CloseStart ];

    /// <summary>Whether <paramref name="inner"/> lies inside the content of <paramref name="outer"/>.</summary>
    internal static bool Contains( SourceElement outer, SourceElement inner ) => CitationNotes.Inside( outer, inner );

    internal CitationRefreshDocument Edited() => new( Path, Source, SourceText.ApplyEdits( Source, Edits.OrderBy( edit => edit.Start ), ct ) );
}


/// <summary>
/// Refresh (#394): re-renders the book's generated citations and its generated bibliography with the project style and locale and
/// the current reading order, so numbers, positions such as ibid and year suffixes follow the book as it is now. In a note style a
/// generated citation lives in a footnote linked from its place (<see cref="CitationNotes"/>): the refresh renumbers the note
/// references, moves a generated citation in the text into a new footnote, and an in-text style moves it back into the text. Linked
/// printed or OCR text is never rewritten, and a generated citation the author edited is kept as written; both are reported with the
/// text the style renders. Preparing the plan changes nothing; <see cref="CitationSession.RefreshCitationsAsync"/> commits it as one
/// Undo step.
/// </summary>
public static partial class CitationRefresh
{
    /// <summary>How the refresh rewrites a generated citation: where it is, from the text into a footnote, or from its footnote into the text.</summary>
    private enum Rewrite
    {
        InPlace = 1,
        IntoNote,
        IntoText
    }

    /// <summary>
    /// A generated citation the refresh rewrites, renumbers or both: its element, the footnote it is in, its text and rendering, how
    /// it is rewritten (null when only its note number changes) and whether its note reference is renumbered.
    /// </summary>
    private sealed record GeneratedSpan( ReadingOrderCitation Citation, int Position, SourceElement Element, CitationNote? Note, string Text,
        CslRenderedCitation Rendering, Rewrite? RewriteKind, bool Renumber )
    {
        internal CitationAnchor Anchor => Citation.Occurrence.Anchor;

        internal string RenderedText => CitationLinks.Visible( Rendering.Xhtml, 0, Rendering.Xhtml.Length );

        internal string Label => CitationNotes.Label( Position );
    }

    /// <summary>A rewrite of the visible text of one element for a citation: the element, its text length before and the change in length.</summary>
    private sealed record TextChange( ReadingOrderCitation Citation, SourceElement Element, int Length, int Growth );

    /// <summary>
    /// Prepares the refresh of the book's citations and generated bibliography. A saved style that cannot be resolved, and a book with
    /// neither citations in its reading order nor a generated bibliography, are refused.
    /// </summary>
    public static CitationRefreshPlan Prepare( CitationLibrary library, Book revision, CancellationToken ct = default )
    {
        ArgumentNullException.ThrowIfNull( library );
        ArgumentNullException.ThrowIfNull( revision );
        var snapshot = BookRevision.Capture( revision );
        var choice = CitationStyles.Choice( library, ct );
        var order = CitationReadingOrder.Of( library, revision, ct );
        var bibliography = BibliographyGeneration.GeneratedIn( revision, ct );
        if ( order.Citations.IsEmpty && bibliography is null )
        {
            throw new BookOperationRefusedException( ReferenceUiText.CitationRefreshHasNothing );
        }

        var scope = CitationScope.From( library, order );
        var rendering = scope.Render( choice, ct );
        var documents = new Dictionary<string, RefreshedDocument>( StringComparer.Ordinal );
        var citations = CitationRenderings( order, scope, choice, rendering, revision, Document, ct );
        rendering = rendering with
        {
            Findings = [ .. citations.Renderings.SelectMany( entry => entry.Findings ).Distinct() ]
        };
        List<CitationRefreshKept> kept = [];
        var notes = new CitationNote?[ order.Citations.Length ];
        var spans = GeneratedSpans( order, citations.Citations, Document, choice.Option.Style.IsNoteStyle, notes, kept, ct );
        var anchors = library.Occurrences.Select( occurrence => occurrence.Anchor ).ToArray();
        List<CitationRefreshChange> changes = [];
        List<TextChange> rewritten = [];
        var ids = new Lazy<Func<string, string>>( () => CitationLinks.ElementIds( revision, [] ) );
        foreach ( var span in spans )
        {
            var document = documents[ span.Anchor.Path ];
            if ( span.RewriteKind is { } rewrite )
            {
                changes.Add( Rewritten( span, rewrite, document, rewritten, () => NoteInsertion( span, document, order, notes ), ids ) );
                anchors[ span.Citation.Index ] = span.Anchor with
                {
                    Text = span.RenderedText
                };
            }
            if ( span.Renumber )
            {
                changes.Add( Renumbered( span, document, rewritten ) );
            }
        }
        foreach ( var ( citation, growth ) in EnclosingGrowth( order, rewritten, documents ) )
        {
            anchors[ citation.Index ] = citation.Occurrence.Anchor with
            {
                Start = citation.Occurrence.Anchor.Start + growth
            };
        }

        if ( bibliography is not null )
        {
            var holder = Document( bibliography );
            var language = BibliographyGeneration.Language( choice, revision, holder.Elements );
            var listed = citations.Languages.TryGetValue( language, out var known ) ? known : scope.Render( choice, language, ct );
            rendering = rendering with
            {
                Findings = [ .. rendering.Findings.Concat( listed.Findings ).Distinct() ]
            };
            BibliographyGeneration.PlanRefresh( holder, listed, library.Bibliography, changes, kept );
        }

        ImmutableArray<CitationRefreshDocument> edited = [ .. documents.Values.Where( document => document.Edits.Count > 0 ).Select( document => document.Edited() ) ];
        var updated = anchors.SequenceEqual( library.Occurrences.Select( occurrence => occurrence.Anchor ) ) ? library : library with
        {
            Occurrences = [ .. library.Occurrences.Select( ( occurrence, index ) => occurrence.Anchor == anchors[ index ] ? occurrence : occurrence with
            {
                Anchor = anchors[ index ]
            } ) ]
        };
        return new( library, snapshot, choice, rendering, order.LeftOut, [ .. changes ], [ .. kept ], edited, updated );

        RefreshedDocument Document( string path )
        {
            if ( documents.TryGetValue( path, out var document ) )
                return document;
            document = new( path, revision.GetDocumentSource( path ), ct );
            documents[ path ] = document;
            return document;
        }
    }

    /// <summary>
    /// The rendering of each citation in reading order, in the language at its place (<see cref="CitationStyleChoice.LanguageAt"/>),
    /// which is its note reference for a citation in a footnote, and the renderings made: the book renders once per language, each
    /// time with all its citations, as Add citation (#388) renders a new one, so a refresh right after an add finds the added text
    /// current. <paramref name="rendering"/> is the rendering without a language, which serves the style's default language.
    /// </summary>
    private static ( CslRenderedCitation[] Citations, IEnumerable<CslRendering> Renderings, IReadOnlyDictionary<string, CslRendering> Languages ) CitationRenderings( CitationReadingOrder order, CitationScope scope,
        CitationStyleChoice choice, CslRendering rendering, Book revision, Func<string, RefreshedDocument> document, CancellationToken ct )
    {
        var renderings = new Dictionary<string, CslRendering>( StringComparer.Ordinal )
        {
            [ choice.LanguageAt( null ) ] = rendering
        };
        var citations = new CslRenderedCitation[ order.Citations.Length ];
        for ( var position = 0; position < citations.Length; position ++ )
        {
            var occurrence = order.Citations[ position ].Occurrence;
            var source = document( occurrence.Anchor.Path );
            var element = source.Element( occurrence.Anchor.ElementId );
            var place = element is null ? null : CitationNotes.Of( source.Elements, element )?.Reference ?? element;
            var language = choice.LanguageIn( place, revision );
            if ( !renderings.TryGetValue( language, out var rendered ) )
            {
                rendered = scope.Render( choice, language, ct );
                renderings[ language ] = rendered;
            }
            var clusterId = occurrence.Id.ToString( "D" );
            citations[ position ] = rendered.Citations.Single( citation => citation.ClusterId == clusterId );
        }
        return ( citations, renderings.Values, renderings );
    }

    /// <summary>
    /// The generated citations whose rendering, form or note number changed, in reading order, with the footnote of each generated
    /// citation in <paramref name="notes"/>. Linked text whose rendering differs, a generated citation whose text was edited after it
    /// was generated, one the style renders empty, one inside the text of a linked citation and a footnote holding more than its
    /// citation are kept as written and reported instead. In a note style a note reference is renumbered unless it lies in linked text.
    /// </summary>
    private static List<GeneratedSpan> GeneratedSpans( CitationReadingOrder order, CslRenderedCitation[] rendered, Func<string, RefreshedDocument> document,
        bool noteStyle, CitationNote?[] notes, List<CitationRefreshKept> kept, CancellationToken ct )
    {
        List<GeneratedSpan> spans = [];
        for ( var position = 1; position <= order.Citations.Length; position ++ )
        {
            ct.ThrowIfCancellationRequested();
            var citation = order.Citations[ position - 1 ];
            var anchor = citation.Occurrence.Anchor;
            var output = rendered[ position - 1 ];
            if ( citation.Occurrence.Ownership == CitationOwnership.LinkedExisting )
            {
                if ( output.Text != anchor.Text )
                {
                    kept.Add( new( CitationRefreshKeptReason.LinkedText, anchor.Path, anchor.ElementId, anchor.Text, output.Text ) );
                }
                continue;
            }

            var source = document( anchor.Path );
            var element = source.Element( anchor.ElementId );
            var text = element is null ? "" : source.Text( element );
            var note = element is null ? null : CitationNotes.Of( source.Elements, element );
            notes[ position - 1 ] = note;
            var place = note?.Reference ?? element;
            var insideLinked = place is not null && InsideLinkedText( order, source, citation, place, source.Text( place ) );
            var renumber = noteStyle && note is not null && !insideLinked && source.Text( note.Reference ) != CitationNotes.Label( position );
            Rewrite? rewrite = null;
            if ( element is null || text != anchor.Text )
            {
                kept.Add( new( CitationRefreshKeptReason.ManualEdit, anchor.Path, anchor.ElementId, text, output.Text ) );
            }
            else if ( string.IsNullOrWhiteSpace( output.Text ) )
            {
                kept.Add( new( CitationRefreshKeptReason.RendersEmpty, anchor.Path, anchor.ElementId, text, output.Text ) );
            }
            else if ( insideLinked )
            {
                kept.Add( new( CitationRefreshKeptReason.InsideLinkedText, anchor.Path, anchor.ElementId, text, output.Text ) );
            }
            else if ( !noteStyle && note is not null && !CitationNotes.HoldsOnly( source.Source, source.Elements, note, element ) )
            {
                kept.Add( new( CitationRefreshKeptReason.NoteEdited, anchor.Path, anchor.ElementId, text, output.Text ) );
            }
            else
            {
                rewrite = RewriteOf( noteStyle, note, source, element, output );
            }

            if ( rewrite is not null || renumber )
            {
                spans.Add( new( citation, position, element!, note, text, output, rewrite, renumber ) );
            }
        }
        return spans;
    }

    /// <summary>
    /// How a generated citation that may be rewritten changes: a note style moves one in the text into a footnote, unless it already is
    /// in the text of a note; an in-text style moves one out of its footnote; otherwise it is rewritten where it is when its rendering
    /// changed.
    /// </summary>
    private static Rewrite? RewriteOf( bool noteStyle, CitationNote? note, RefreshedDocument source, SourceElement element, CslRenderedCitation output ) => ( noteStyle, note ) switch
    {
        ( true, null ) when !CitationNotes.InNote( source.Elements, element.Start ) => Rewrite.IntoNote,
        ( false, not null ) => Rewrite.IntoText,
        _ => source.Content( element ) != output.Xhtml ? Rewrite.InPlace : null
    };

    /// <summary>Whether the generated citation's place, its element or its note reference, lies inside the anchored text of another citation in its document.</summary>
    private static bool InsideLinkedText( CitationReadingOrder order, RefreshedDocument document, ReadingOrderCitation generated, SourceElement place, string text ) =>
        EnclosingAnchors( order, document, generated, place )
            .Select( entry => ( entry.Citation.Occurrence.Anchor, entry.Offset ) )
            .Any( entry => entry.Anchor.Start < entry.Offset + text.Length && entry.Offset < entry.Anchor.Start + entry.Anchor.Text.Length );

    /// <summary>
    /// How far the anchor of each citation moves whose anchor element encloses rewritten text before its own: by the change in that
    /// text's length, so the anchor keeps naming its text.
    /// </summary>
    private static Dictionary<ReadingOrderCitation, int> EnclosingGrowth( CitationReadingOrder order, List<TextChange> changes, Dictionary<string, RefreshedDocument> documents )
    {
        var growth = new Dictionary<ReadingOrderCitation, int>( ReferenceEqualityComparer.Instance );
        foreach ( var change in changes )
        {
            var document = documents[ change.Citation.Occurrence.Anchor.Path ];
            foreach ( var entry in EnclosingAnchors( order, document, change.Citation, change.Element ).Where( entry => entry.Citation.Occurrence.Anchor.Start >= entry.Offset + change.Length ) )
            {
                growth[ entry.Citation ] = growth.GetValueOrDefault( entry.Citation ) + change.Growth;
            }
        }
        return growth;
    }

    /// <summary>
    /// The other citations of the document whose anchor element encloses <paramref name="element"/>, with the offset of that element's
    /// text in their element's text.
    /// </summary>
    private static IEnumerable<( ReadingOrderCitation Citation, int Offset )> EnclosingAnchors( CitationReadingOrder order, RefreshedDocument document,
        ReadingOrderCitation generated, SourceElement element )
    {
        foreach ( var citation in order.Citations )
        {
            var anchor = citation.Occurrence.Anchor;
            if ( citation.Index == generated.Index || anchor.Path != document.Path || document.Element( anchor.ElementId ) is not { } container ||
                !RefreshedDocument.Contains( container, element ) )
                continue;
            yield return ( citation, CitationLinks.Visible( document.Source, container.OpenEnd, element.OpenEnd ).Length );
        }
    }
}
