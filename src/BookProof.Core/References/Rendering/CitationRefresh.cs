namespace Vipl.BookProof.Core;

/// <summary>What one refresh change rewrites.</summary>
public enum CitationRefreshTarget
{
    /// <summary>The text of a citation that Add citation generated.</summary>
    Citation = 1,

    /// <summary>An entry of the generated bibliography: changed or moved, added (nothing before) or removed (nothing after).</summary>
    BibliographyEntry,

    /// <summary>The language of the generated bibliography section.</summary>
    BibliographyLanguage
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
    BibliographyEdited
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
    internal static bool Contains( SourceElement outer, SourceElement inner ) =>
        !outer.Empty && outer.Start != inner.Start && outer.OpenEnd <= inner.Start && inner.End <= outer.CloseStart;

    internal CitationRefreshDocument Edited() => new( Path, Source, SourceText.ApplyEdits( Source, Edits.OrderBy( edit => edit.Start ), ct ) );
}

/// <summary>
/// Refresh (#394): re-renders the book's generated citations and its generated bibliography with the project style and locale and
/// the current reading order, so numbers, positions such as ibid and year suffixes follow the book as it is now. Linked printed or
/// OCR text is never rewritten, and a generated citation the author edited is kept as written; both are reported with the text the
/// style renders. Preparing the plan changes nothing; <see cref="EditingSession.RefreshCitationsAsync"/> commits it as one Undo step.
/// </summary>
public static class CitationRefresh
{
    /// <summary>A generated citation whose element content the refresh replaces with its new rendering.</summary>
    private sealed record GeneratedSpan( ReadingOrderCitation Citation, int Position, SourceElement Element, string Text, CslRenderedCitation Rendering )
    {
        internal string RenderedText => CitationLinks.Visible( Rendering.Xhtml, 0, Rendering.Xhtml.Length );

        internal int Growth => RenderedText.Length - Text.Length;
    }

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
        var bibliography = BibliographyGeneration.GeneratedIn( revision );
        if ( order.Citations.IsEmpty && bibliography is null )
        {
            throw new BookOperationRefusedException( ErrorText.CitationRefreshHasNothing );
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
        var spans = GeneratedSpans( order, citations.Citations, Document, kept, ct );
        var anchors = library.Occurrences.Select( occurrence => occurrence.Anchor ).ToArray();
        List<CitationRefreshChange> changes = [];
        foreach ( var span in spans )
        {
            var anchor = span.Citation.Occurrence.Anchor;
            var document = documents[ anchor.Path ];
            document.Edits.Add( ( span.Element.OpenEnd, span.Element.CloseStart - span.Element.OpenEnd, span.Rendering.Xhtml ) );
            anchors[ span.Citation.Index ] = anchor with
            {
                Text = span.RenderedText
            };
            changes.Add( new( CitationRefreshTarget.Citation, anchor.Path, anchor.ElementId, span.Position, span.Text, span.RenderedText ) );
        }
        foreach ( var ( citation, growth ) in EnclosingGrowth( order, spans, documents ) )
        {
            anchors[ citation.Index ] = citation.Occurrence.Anchor with
            {
                Start = citation.Occurrence.Anchor.Start + growth
            };
        }

        if ( bibliography is not null )
        {
            BibliographyGeneration.PlanRefresh( Document( bibliography ), rendering, changes, kept );
        }

        ImmutableArray<CitationRefreshDocument> edited = [ .. documents.Values.Where( document => document.Edits.Count > 0 ).Select( document => document.Edited() ) ];
        var updated = spans.Count == 0 ? library : library with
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
    /// The rendering of each citation in reading order, in the language at its anchor (<see cref="CitationStyleChoice.LanguageAt"/>),
    /// and the renderings made: the book renders once per language, each time with all its citations, as Add citation (#388) renders
    /// a new one, so a refresh right after an add finds the added text current. <paramref name="rendering"/> is the rendering without
    /// a language, which serves the style's default language.
    /// </summary>
    private static ( CslRenderedCitation[] Citations, IEnumerable<CslRendering> Renderings ) CitationRenderings( CitationReadingOrder order, CitationScope scope,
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
            var language = choice.LanguageIn( document( occurrence.Anchor.Path ).Element( occurrence.Anchor.ElementId ), revision );
            if ( !renderings.TryGetValue( language, out var rendered ) )
            {
                rendered = scope.Render( choice, language, ct );
                renderings[ language ] = rendered;
            }
            var clusterId = occurrence.Id.ToString( "D" );
            citations[ position ] = rendered.Citations.Single( citation => citation.ClusterId == clusterId );
        }
        return ( citations, renderings.Values );
    }

    /// <summary>
    /// The generated citations whose rendering changed, in reading order. Linked text whose rendering differs, a generated citation
    /// whose text was edited after it was generated, one the style renders empty and one inside the text of a linked citation are
    /// kept as written and reported instead.
    /// </summary>
    private static List<GeneratedSpan> GeneratedSpans( CitationReadingOrder order, CslRenderedCitation[] rendered, Func<string, RefreshedDocument> document,
        List<CitationRefreshKept> kept, CancellationToken ct )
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
            if ( element is null || text != anchor.Text )
            {
                kept.Add( new( CitationRefreshKeptReason.ManualEdit, anchor.Path, anchor.ElementId, text, output.Text ) );
            }
            else if ( string.IsNullOrWhiteSpace( output.Text ) )
            {
                kept.Add( new( CitationRefreshKeptReason.RendersEmpty, anchor.Path, anchor.ElementId, text, output.Text ) );
            }
            else if ( InsideLinkedText( order, source, citation, element, text ) )
            {
                kept.Add( new( CitationRefreshKeptReason.InsideLinkedText, anchor.Path, anchor.ElementId, text, output.Text ) );
            }
            else if ( source.Content( element ) != output.Xhtml )
            {
                spans.Add( new( citation, position, element, text, output ) );
            }
        }
        return spans;
    }

    /// <summary>Whether the generated citation's text lies inside the anchored text of another citation in its document.</summary>
    private static bool InsideLinkedText( CitationReadingOrder order, RefreshedDocument document, ReadingOrderCitation generated, SourceElement element, string text ) =>
        EnclosingAnchors( order, document, generated, element )
            .Select( entry => ( entry.Citation.Occurrence.Anchor, entry.Offset ) )
            .Any( entry => entry.Anchor.Start < entry.Offset + text.Length && entry.Offset < entry.Anchor.Start + entry.Anchor.Text.Length );

    /// <summary>
    /// How far the anchor of each citation moves whose anchor element encloses rewritten generated citations before its text: by the
    /// change in their text length, so the anchor keeps naming its text.
    /// </summary>
    private static Dictionary<ReadingOrderCitation, int> EnclosingGrowth( CitationReadingOrder order, List<GeneratedSpan> spans, Dictionary<string, RefreshedDocument> documents )
    {
        var growth = new Dictionary<ReadingOrderCitation, int>( ReferenceEqualityComparer.Instance );
        foreach ( var span in spans )
        {
            var document = documents[ span.Citation.Occurrence.Anchor.Path ];
            foreach ( var entry in EnclosingAnchors( order, document, span.Citation, span.Element ).Where( entry => entry.Citation.Occurrence.Anchor.Start >= entry.Offset + span.Text.Length ) )
            {
                growth[ entry.Citation ] = growth.GetValueOrDefault( entry.Citation ) + span.Growth;
            }
        }
        return growth;
    }

    /// <summary>
    /// The other citations of the document whose anchor element encloses the generated citation's element, with the offset of the
    /// generated citation's text in their element's text.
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
