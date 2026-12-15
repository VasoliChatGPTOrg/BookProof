using AngleSharp.Dom;

namespace Vipl.BookProof.References;

/// <summary>A citation whose anchor element encloses the caret, with its resolved anchor and the element's content start in the source.</summary>
internal sealed record AnchoredCitation( int Index, CitationOccurrence Occurrence, int ContentStart, int ContentEnd );

/// <summary>The citations before and after an insertion point in reading order, and those whose anchor element encloses it.</summary>
internal sealed record CitationPlacementOrder( ImmutableArray<CitationOccurrence> Before, ImmutableArray<CitationOccurrence> After, ImmutableArray<AnchoredCitation> Enclosing );

/// <summary>
/// One citation in the book's reading order: its index in the library, the occurrence with its anchor resolved to the spine
/// document and offset where it is now, and the document's spine position.
/// </summary>
internal sealed record ReadingOrderCitation( int Index, CitationOccurrence Occurrence, int Document );

/// <summary>
/// The one owner of the order in which a book's citations are read, shared by Add citation numbering (#388), the generated
/// bibliography (#393) and Refresh (#394). Reading order is the spine: a citation counts when its anchor resolves in a spine
/// document (<see cref="CitationAnchors.Resolve"/> looks only there), ordered by the document's spine position, then by where its
/// anchored text starts in that document's text, so a citation inside the element of another reads before that one's text when it
/// comes first. A citation in a note is read where the text refers to that note (#394). A citation whose anchor does not
/// resolve in the spine — its text removed or edited, its ID ambiguous, or its document outside the spine — is left out of every
/// command alike and counted in <see cref="LeftOut"/>, so each command can tell the reader. Add citation refuses a caret outside
/// the spine for the same reason.
/// </summary>
public sealed class CitationReadingOrder
{
    private CitationReadingOrder( ImmutableArray<ReadingOrderCitation> citations, int leftOut )
    {
        Citations = citations;
        LeftOut = leftOut;
    }

    internal ImmutableArray<ReadingOrderCitation> Citations { get; }

    /// <summary>The citations in reading order, each with its anchor resolved to where its text is now.</summary>
    public ImmutableArray<CitationOccurrence> Occurrences => [ .. Citations.Select( citation => citation.Occurrence ) ];

    /// <summary>The library's citations left out because their anchor does not resolve in a spine document.</summary>
    public int LeftOut { get; }

    /// <summary>Orders the library's citations by spine document and text position, leaving out those that do not resolve.</summary>
    public static CitationReadingOrder Of( CitationLibrary library, Book revision, CancellationToken ct = default )
    {
        ArgumentNullException.ThrowIfNull( library );
        ArgumentNullException.ThrowIfNull( revision );
        var spine = SpinePositions( revision );
        var textStarts = new Dictionary<string, Dictionary<string, int>>( StringComparer.Ordinal );
        List<( ReadingOrderCitation Citation, int Text )> located = [];
        var leftOut = 0;
        for ( var index = 0; index < library.Occurrences.Length; index ++ )
        {
            ct.ThrowIfCancellationRequested();
            var occurrence = library.Occurrences[ index ];
            if ( CitationAnchors.Resolve( revision, occurrence.Anchor ) is not { Status: CitationAnchorStatus.Resolved, Path: { } path, ElementId: { } id, Start: { } start } ||
                !spine.TryGetValue( path, out var document ) )
            {
                leftOut ++;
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
            located.Add( ( new( index, resolved, document ), TextPosition( revision, path, id, start, textStarts ) ) );
        }

        ImmutableArray<ReadingOrderCitation> ordered =
        [
            .. located
                .OrderBy( entry => entry.Citation.Document )
                .ThenBy( entry => entry.Text )
                .Select( entry => entry.Citation )
        ];
        return new( ordered, leftOut );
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
            if ( elements.FirstOrDefault( candidate => candidate.Id == anchor.ElementId ) is not { } element )
                continue;

            bool precedes;
            if ( !element.Empty && element.OpenEnd <= caret && caret <= element.CloseStart )
            {
                enclosing.Add( new( citation.Index, citation.Occurrence, element.OpenEnd, element.CloseStart ) );
                precedes = anchor.Start < CitationLinks.Visible( source, element.OpenEnd, caret ).Length;
            }
            else
            {
                precedes = CitationNotes.ReadAt( elements, element ).OpenEnd <= caret;
            }
            ( precedes ? before : after ).Add( citation.Occurrence );
        }
        return new( [ .. before ], [ .. after ], [ .. enclosing ] );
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
