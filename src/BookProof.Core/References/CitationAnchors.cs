using AngleSharp.Dom;

namespace Vipl.BookProof.Core;

public enum CitationAnchorStatus
{
    Resolved, Missing, Ambiguous, TextChanged
}

public sealed record CitationAnchorResolution( CitationAnchorStatus Status, string? Path = null,
    string? ElementId = null, int? Start = null, int? Length = null );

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

    internal static CitationLibrary? Relocate( CitationLibrary library, Book revision, string from, string to )
    {
        if ( library.Occurrences.IsEmpty || revision.Documents.FirstOrDefault( document => document.Path == to ) is not { } target )
            return null;

        var previous = revision.Documents.FirstOrDefault( document => document.Path == from );
        var occurrences = library.Occurrences.ToBuilder();
        var changed = false;
        for ( var index = 0; index < occurrences.Count; index ++ )
        {
            var occurrence = occurrences[ index ];
            var anchor = occurrence.Anchor;
            if ( anchor.Path != from || previous?.Dom.GetElementById( anchor.ElementId ) is not null ||
                ResolveIn( [ target ], anchor ) is not { Status: CitationAnchorStatus.Resolved, Start: { } start } )
                continue;

            occurrences[ index ] = occurrence with
            {
                Anchor = anchor with
                {
                    Path = to,
                    Start = start
                }
            };
            changed = true;
        }
        return changed ? library with
        {
            Occurrences = occurrences.ToImmutable()
        } : null;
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
        if ( start > text.Length - quote.Length || !text.AsSpan( start, quote.Length ).SequenceEqual( quote ) )
        {
            start = text.IndexOf( quote, StringComparison.Ordinal );
            if ( start < 0 )
                return new( CitationAnchorStatus.TextChanged );
            if ( text.IndexOf( quote, start + 1, StringComparison.Ordinal ) >= 0 )
                return new( CitationAnchorStatus.Ambiguous );
        }

        return new( CitationAnchorStatus.Resolved, path, anchor.ElementId, start, quote.Length );
    }
}
