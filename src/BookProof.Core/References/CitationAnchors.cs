using IElement = AngleSharp.Dom.IElement;

namespace Vipl.BookProof.Core;

public enum CitationAnchorStatus
{
    Resolved, Missing, Ambiguous, TextChanged
}

public sealed record CitationAnchorResolution( CitationAnchorStatus Status, string? Path = null,
    string? ElementId = null, int? Start = null, int? Length = null );

/// <summary>
/// Where an anchor is in its document's source: its text when <paramref name="Exact"/>, otherwise its whole element, whose content
/// starts at <paramref name="ContentStart"/>.
/// </summary>
public sealed record AnchorSourcePlace( string Path, int Offset, int Length, bool Exact, int ContentStart );

/// <summary>Maps a batch of resolved anchors to source positions, parsing each document once per operation.</summary>
public sealed class CitationSourceMap( Book book, CancellationToken ct = default )
{
    private readonly Dictionary<string, SourceElement[]> _elements = new( StringComparer.Ordinal );

    public AnchorSourcePlace? Place( CitationAnchorResolution resolution, CitationAnchor anchor ) =>
        CitationAnchors.SourcePlace( book, resolution, anchor, Elements );

    private SourceElement[] Elements( string path )
    {
        if ( _elements.TryGetValue( path, out var read ) )
            return read;

        read = [ .. SourceXml.Read( book.GetDocumentSource( path ), ct ) ];
        _elements.Add( path, read );
        return read;
    }
}

public static class CitationAnchors
{
    /// <summary>
    /// Locates the saved XHTML fragment in the committed spine. IDs are resource-local.
    /// When an ID disappears from its saved path after a move, it must be unique in the spine.
    /// </summary>
    public static CitationAnchorResolution Resolve( Book revision, CitationAnchor anchor )
    {
        ArgumentNullException.ThrowIfNull( revision );
        ArgumentNullException.ThrowIfNull( anchor );
        if ( string.IsNullOrWhiteSpace( anchor.Path ) || string.IsNullOrWhiteSpace( anchor.ElementId ) ||
            string.IsNullOrEmpty( anchor.Text ) || anchor.Start < 0 )
            return new( CitationAnchorStatus.Missing );

        var documents = revision.Documents;
        var saved = documents.FirstOrDefault( document => document.Path == anchor.Path );
        if ( saved is not null && ResolveIn( [ saved ], anchor ) is { } local )
            return local;

        return ResolveIn( documents.Where( document => document != saved ), anchor ) ?? new( CitationAnchorStatus.Missing );
    }

    /// <summary>
    /// Where a resolved citation is in its document's source: the cited text itself when it is written there as it
    /// reads, otherwise its whole anchor element. Null when the anchor does not resolve.
    /// </summary>
    public static ( string Path, int Offset, int Length )? SourceRange( Book revision, CitationAnchor anchor, CancellationToken ct = default )
    {
        if ( Resolve( revision, anchor ) is not { Status: CitationAnchorStatus.Resolved } resolved )
            return null;

        return SourcePlace( revision, resolved, anchor, path => [ .. SourceXml.Read( revision.GetDocumentSource( path ), ct ) ] ) is { } place
            ? ( place.Path, place.Offset, place.Length )
            : null;
    }

    /// <summary>
    /// Where a resolved anchor is in its document's source, reading the elements of a source through <paramref name="elements"/> so
    /// that a caller placing many anchors (#608) reads each document once. <see cref="AnchorSourcePlace.Exact"/> is false when the
    /// place is the whole anchor element because the text is not written there as it reads.
    /// </summary>
    internal static AnchorSourcePlace? SourcePlace( Book revision, CitationAnchorResolution resolved, CitationAnchor anchor, Func<string, SourceElement[]> elements )
    {
        if ( resolved is not { Status: CitationAnchorStatus.Resolved, Path: { } path, ElementId: { } id, Start: { } start } )
            return null;

        var source = revision.GetDocumentSource( path );
        if ( elements( path ).FirstOrDefault( candidate => candidate.Id == id ) is not { } element )
            return null;

        // Markup or an entity inside the cited text makes the source differ from what is read; the element is then the place.
        var text = revision.Documents.First( document => document.Path == path ).Dom.All.First( candidate => candidate.Id == id ).TextContent;
        var written = Occurrences( source.AsSpan( element.Start, element.End - element.Start ), anchor.Text );
        var read = Occurrences( text, anchor.Text );
        var ordinal = read.IndexOf( start );
        return ordinal >= 0 && written.Count == read.Count
            ? new( path, element.Start + written[ ordinal ], anchor.Text.Length, true, element.OpenEnd )
            : new( path, element.Start, element.End - element.Start, false, element.OpenEnd );
    }

    private static List<int> Occurrences( ReadOnlySpan<char> text, string quote )
    {
        List<int> found = [];
        for ( var at = text.IndexOf( quote, StringComparison.Ordinal ); at >= 0; )
        {
            found.Add( at );
            var next = text[ ( at + 1 ) .. ].IndexOf( quote, StringComparison.Ordinal );
            at = next < 0 ? - 1 : at + 1 + next;
        }

        return found;
    }

    /// <summary>Whether the anchor resolves exactly where it is saved: its path, element and offset.</summary>
    public static bool ResolvesAsSaved( Book revision, CitationAnchor anchor ) =>
        Resolve( revision, anchor ) is { Status: CitationAnchorStatus.Resolved } resolved && resolved.Path == anchor.Path && resolved.Start == anchor.Start;

    internal static CitationLibrary? Relocate( CitationLibrary library, Book revision, string from, string to )
    {
        if ( library.Occurrences.IsEmpty || Relocation( revision, from, to ) is not { } move )
            return null;

        var occurrences = library.Occurrences.ToBuilder();
        var changed = false;
        for ( var index = 0; index < occurrences.Count; index ++ )
        {
            if ( move( occurrences[ index ].Anchor ) is not { } anchor )
                continue;

            occurrences[ index ] = occurrences[ index ] with
            {
                Anchor = anchor
            };
            changed = true;
        }
        return changed ? library with
        {
            Occurrences = occurrences.ToImmutable()
        } : null;
    }

    /// <summary>
    /// After a rename or split from <paramref name="from"/> to <paramref name="to"/>, moves an anchor whose element left its saved
    /// document and resolves in the target; null for an anchor that stays. The citation library and the reference systems (#606) share it.
    /// </summary>
    internal static Func<CitationAnchor, CitationAnchor?>? Relocation( Book revision, string from, string to )
    {
        if ( revision.Documents.FirstOrDefault( document => document.Path == to ) is not { } target )
            return null;

        var previous = revision.Documents.FirstOrDefault( document => document.Path == from );
        return anchor => anchor.Path != from || previous?.Dom.GetElementById( anchor.ElementId ) is not null ||
            ResolveIn( [ target ], anchor ) is not { Status: CitationAnchorStatus.Resolved, Start: { } start }
                ? null
                : anchor with
                {
                    Path = to,
                    Start = start
                };
    }

    private static CitationAnchorResolution? ResolveIn( IEnumerable<ContentDocument> documents, CitationAnchor anchor )
    {
        ( string Path, IElement Element )? target = null;
        foreach ( var document in documents )
        {
            foreach ( var element in document.Dom.All.Where( element => element.Id == anchor.ElementId ) )
            {
                if ( target is not null )
                    return new( CitationAnchorStatus.Ambiguous );
                target = ( document.Path, element );
            }
        }

        return target is { } found ? LocateRange( found.Path, found.Element.TextContent, anchor ) : null;
    }

    /// <summary>Offsets count UTF-16 units in DOM textContent, including descendant inline text.</summary>
    private static CitationAnchorResolution LocateRange( string path, string text, CitationAnchor anchor )
    {
        var quote = anchor.Text;
        var start = anchor.Start;
        if ( start <= text.Length - quote.Length && text.AsSpan( start, quote.Length ).SequenceEqual( quote ) )
            return new( CitationAnchorStatus.Resolved, path, anchor.ElementId, start, quote.Length );

        start = text.IndexOf( quote, StringComparison.Ordinal );
        if ( start < 0 )
            return new( CitationAnchorStatus.TextChanged );
        if ( text.IndexOf( quote, start + 1, StringComparison.Ordinal ) >= 0 )
            return new( CitationAnchorStatus.Ambiguous );
        return new( CitationAnchorStatus.Resolved, path, anchor.ElementId, start, quote.Length );
    }
}
