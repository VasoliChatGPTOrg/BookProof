using AngleSharp.Dom;
using Vipl.BookProof.EpubNavigation;

namespace Vipl.BookProof.References;

/// <summary>A citation whose anchor element encloses the caret, with its resolved anchor and the element's content start in the source.</summary>
internal sealed record AnchoredCitation( int Index, CitationOccurrence Occurrence, int ContentStart, int ContentEnd );

/// <summary>The citations before and after an insertion point in reading order, and those whose anchor element encloses it.</summary>
internal sealed record CitationPlacementOrder( ImmutableArray<CitationOccurrence> Before, ImmutableArray<CitationOccurrence> After, ImmutableArray<AnchoredCitation> Enclosing );

/// <summary>
/// One citation in the book's reading order: its index in the library, the occurrence with its anchor resolved to the spine
/// document and offset where it is now, and the document's spine position.
/// </summary>
/// <param name="Note">
/// For a citation in a note of another document (an endnote, #687), the path and ID of that note, whose one reference in
/// <paramref name="Document"/> is where the citation is read; null when the citation is read in its own document.
/// </param>
internal sealed record ReadingOrderCitation( int Index, CitationOccurrence Occurrence, int Document, ( string Path, string Id )? Note = null );

/// <summary>
/// The one owner of the order in which a book's citations are read, shared by Add citation numbering (#388), the generated
/// bibliography (#393) and Refresh (#394). Reading order is the spine: a citation counts when its anchor resolves in a spine
/// document (<see cref="CitationAnchors.Resolve"/> looks only there), ordered by the document's spine position, then by where its
/// anchored text starts in that document's text, so a citation inside the element of another reads before that one's text when it
/// comes first. A citation in a note is read where the text refers to that note (#394), also when that reference is in another
/// document, as for endnotes collected in a notes document (#687). A citation whose anchor does not
/// resolve in the spine — its text removed or edited, its ID ambiguous, or its document outside the spine — is left out of every
/// command alike and counted in <see cref="LeftOut"/>, so each command can tell the reader. Add citation refuses a caret outside
/// the spine for the same reason.
/// </summary>
public sealed class CitationReadingOrder
{
    private CitationReadingOrder( ImmutableArray<ReadingOrderCitation> citations, ImmutableArray<( CitationOccurrence Occurrence, CitationAnchorStatus Status )> omitted )
    {
        Citations = citations;
        Omitted = omitted;
    }

    internal ImmutableArray<ReadingOrderCitation> Citations { get; }

    /// <summary>The omitted citations keep their saved anchors and the outcome of the reading-order lookup.</summary>
    internal ImmutableArray<( CitationOccurrence Occurrence, CitationAnchorStatus Status )> Omitted { get; }

    /// <summary>The citations in reading order, each with its anchor resolved to where its text is now.</summary>
    public ImmutableArray<CitationOccurrence> Occurrences => [ .. Citations.Select( citation => citation.Occurrence ) ];

    /// <summary>The library's citations left out because their anchor does not resolve in a spine document.</summary>
    public int LeftOut => Omitted.Length;

    /// <summary>Orders the library's citations by spine document and text position, leaving out those that do not resolve.</summary>
    public static CitationReadingOrder Of( CitationLibrary library, Book revision, CancellationToken ct = default )
    {
        ArgumentNullException.ThrowIfNull( library );
        ArgumentNullException.ThrowIfNull( revision );
        var spine = SpinePositions( revision );
        var textStarts = new Dictionary<string, Dictionary<string, int>>( StringComparer.Ordinal );
        var references = new Lazy<Dictionary<( string Path, string Id ), List<( int Document, int Offset )>>>( () => NoteReferences( revision, ct ) );
        List<( ReadingOrderCitation Citation, int Text )> located = [];
        List<( CitationOccurrence Occurrence, CitationAnchorStatus Status )>? omitted = null;
        for ( var index = 0; index < library.Occurrences.Length; index ++ )
        {
            ct.ThrowIfCancellationRequested();
            var occurrence = library.Occurrences[ index ];
            var resolution = CitationAnchors.Resolve( revision, occurrence.Anchor );
            if ( resolution is not { Status: CitationAnchorStatus.Resolved, Path: { } path, ElementId: { } id, Start: { } start } ||
                !spine.TryGetValue( path, out var document ) )
            {
                var status = resolution.Status == CitationAnchorStatus.Resolved ? CitationAnchorStatus.Missing : resolution.Status;
                ( omitted ??= [] ).Add( ( occurrence, status ) );
                continue;
            }

            var resolved = occurrence with
            {
                Anchor = occurrence.Anchor with
                {
                    Path = path,
                    Start = start
                }
            };
            if ( ReferenceElsewhere( revision, path, id, document, references ) is { } elsewhere )
            {
                located.Add( ( new( index, resolved, elsewhere.Document, ( path, elsewhere.Note ) ), elsewhere.Offset ) );
                continue;
            }

            located.Add( ( new( index, resolved, document ), TextPosition( revision, path, id, start, textStarts ) ) );
        }

        ImmutableArray<ReadingOrderCitation> ordered =
        [
            .. located
                .OrderBy( entry => entry.Citation.Document )
                .ThenBy( entry => entry.Text )
                .Select( entry => entry.Citation )
        ];
        return new( ordered, [ .. omitted ?? [] ] );
    }

    /// <summary>Whether a document is part of the reading order, so a citation in it is counted.</summary>
    internal static bool InReadingOrder( Book revision, string path ) => revision.Documents.Any( document => document.Path == path );

    /// <summary>
    /// The clusters in reading order as the processor renders them: in a note style each citation counts as its own note, numbered
    /// from 1 in reading order; in other styles a cluster is not in a note.
    /// </summary>
    public static ImmutableArray<CslCluster> Numbered( CslStyle style, IEnumerable<CslCluster> clusters ) =>
    [
        .. clusters.Select( ( cluster, index ) => cluster with
        {
            NoteNumber = style.IsNoteStyle ? index + 1 : 0
        } )
    ];

    /// <summary>
    /// Splits the citations around a caret in the document at <paramref name="path"/>, whose edited source and elements are given:
    /// a citation in an earlier spine document, or in an anchor element that ends before the caret, comes before it; a citation whose
    /// anchor element encloses the caret comes before it when its text starts before the caret, and is returned as enclosing. A
    /// citation in a note is placed where its note reference is (<see cref="CitationNotes.ReadAt"/>).
    /// A citation of this document whose anchor element is not in the edited source is left out.
    /// </summary>
    internal CitationPlacementOrder Place( Book revision, string path, string source, SourceElement[] elements, int caret, CancellationToken ct )
    {
        var current = SpinePositions( revision )[ path ];
        List<CitationOccurrence> before = [];
        List<CitationOccurrence> after = [];
        List<AnchoredCitation> enclosing = [];
        foreach ( var citation in Citations )
        {
            ct.ThrowIfCancellationRequested();
            var anchor = citation.Occurrence.Anchor;
            if ( citation.Document != current )
            {
                ( citation.Document < current ? before : after ).Add( citation.Occurrence );
                continue;
            }
            if ( citation.Note is { } note )
            {
                // An endnote citation is read at its one reference in this document (#687).
                if ( elements.FirstOrDefault( candidate => candidate.IsNoteReference && Target( path, candidate.Attribute( MarkupAttributes.Href, "" ) ) == note ) is { } reference )
                {
                    ( reference.OpenEnd <= caret ? before : after ).Add( citation.Occurrence );
                }

                continue;
            }
            if ( elements.FirstOrDefault( candidate => candidate.Id == anchor.ElementId ) is not { } element )
                continue;

            bool precedes;
            if ( !element.Empty && element.OpenEnd <= caret && caret <= element.CloseStart )
            {
                enclosing.Add( new( citation.Index, citation.Occurrence, element.OpenEnd, element.CloseStart ) );
                precedes = anchor.Start < SourceText.Visible( source, element.OpenEnd, caret ).Length;
            }
            else
            {
                precedes = CitationNotes.ReadAt( elements, element ).OpenEnd <= caret;
            }
            ( precedes ? before : after ).Add( citation.Occurrence );
        }
        return new( [ .. before ], [ .. after ], [ .. enclosing ] );
    }

    /// <summary>
    /// Where a citation in a note of another document is read (#687): the note around the citation's element has an ID that exactly one
    /// note reference of the spine links to, and that reference is in another document; its document and text offset. Null otherwise.
    /// </summary>
    private static ( int Document, int Offset, string Note )? ReferenceElsewhere( Book revision, string path, string id, int document,
        Lazy<Dictionary<( string Path, string Id ), List<( int Document, int Offset )>>> references )
    {
        var element = revision.FindDocument( path )!.Dom.All.FirstOrDefault( candidate => candidate.Id == id );
        var note = element?.Ancestors<IElement>().FirstOrDefault( ancestor => Semantics.IsNote( ancestor ) && ancestor.Id is { Length: > 0 } );
        if ( note is null || !references.Value.TryGetValue( ( path, note.Id! ), out var found ) || found is not [ var reference ] || reference.Document == document )
            return null;

        return ( reference.Document, reference.Offset, note.Id! );
    }

    /// <summary>Every note reference of the spine by the note it links to (path and ID), with its document and text offset there.</summary>
    private static Dictionary<( string Path, string Id ), List<( int Document, int Offset )>> NoteReferences( Book revision, CancellationToken ct )
    {
        Dictionary<( string Path, string Id ), List<( int Document, int Offset )>> references = [];
        for ( var index = 0; index < revision.Documents.Count; index ++ )
        {
            ct.ThrowIfCancellationRequested();
            var document = revision.Documents[ index ];
            var offset = 0;
            foreach ( var node in document.Dom.Descendants() )
            {
                switch ( node )
                {
                    case IText text:
                        offset += text.Data.Length;
                        break;
                    case IElement element when Semantics.IsNoteRef( element ) && Target( document.Path, element.GetAttribute( MarkupAttributes.Href ) ) is { } target:
                        if ( !references.TryGetValue( target, out var found ) )
                        {
                            found = [];
                            references[ target ] = found;
                        }
                        found.Add( ( index, offset ) );
                        break;
                }
            }
        }

        return references;
    }

    /// <summary>The document path and ID a note reference in <paramref name="from"/> links to; null for a remote, absolute or fragmentless link.</summary>
    private static ( string Path, string Id )? Target( string from, string? href )
    {
        try
        {
            return BookNotes.Target( from, href ) is ( { } path, { } id ) ? ( path, id ) : null;
        }
        catch ( InvalidDataException )
        {
            return null;
        }
    }

    private static Dictionary<string, int> SpinePositions( Book revision ) => revision.Documents
        .Select( ( document, index ) => ( document.Path, Index: index ) )
        .ToDictionary( entry => entry.Path, entry => entry.Index, StringComparer.Ordinal );

    /// <summary>
    /// Where the anchored text starts in its document's text: the text offset of the anchor element's start plus the anchor's offset
    /// in the element, from an index built once per document. A citation inside another citation's element therefore reads before
    /// that citation's text when it comes first in the text.
    /// </summary>
    private static int TextPosition( Book revision, string path, string id, int start, Dictionary<string, Dictionary<string, int>> textStarts )
    {
        if ( textStarts.TryGetValue( path, out var starts ) )
            return starts[ id ] + start;

        starts = new( StringComparer.Ordinal );
        var references = new Dictionary<string, List<int>>( StringComparer.Ordinal );
        List<IElement> notes = [];
        var offset = 0;
        foreach ( var node in revision.FindDocument( path )!.Dom.Descendants() )
        {
            switch ( node )
            {
                case IElement element:
                    if ( element.Id is { Length: > 0 } elementId )
                    {
                        starts.TryAdd( elementId, offset );
                    }
                    if ( Semantics.IsNoteRef( element ) && element.GetAttribute( MarkupAttributes.Href ) is { } href && href.StartsWith( '#' ) )
                    {
                        var target = Uri.UnescapeDataString( href[ 1 .. ] );
                        if ( !references.TryGetValue( target, out var offsets ) )
                        {
                            offsets = [];
                            references[ target ] = offsets;
                        }
                        offsets.Add( offset );
                    }
                    else if ( Semantics.IsNote( element ) && element.Id is { Length: > 0 } )
                    {
                        notes.Add( element );
                    }
                    break;
                case IText text:
                    offset += text.Data.Length;
                    break;
            }
        }
        ReadNotesAtReferences( starts, references, notes );
        textStarts[ path ] = starts;
        return starts[ id ] + start;
    }

    /// <summary>
    /// A note is read where the text refers to it (#394): every element with an ID inside a note that exactly one reference of the same
    /// document links to starts at that reference, as <see cref="CitationNotes.ReadAt"/> places it in a source.
    /// </summary>
    private static void ReadNotesAtReferences( Dictionary<string, int> starts, Dictionary<string, List<int>> references, List<IElement> notes )
    {
        foreach ( var note in notes )
        {
            if ( !references.TryGetValue( note.Id!, out var offsets ) || offsets is not [ var reference ] )
                continue;
            foreach ( var inner in note.Descendants<IElement>().Where( element => element.Id is { Length: > 0 } ) )
            {
                starts[ inner.Id! ] = reference;
            }
        }
    }
}
