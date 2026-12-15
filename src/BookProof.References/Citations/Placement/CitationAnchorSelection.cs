namespace Vipl.BookProof.References;

/// <summary>Maps an XHTML source selection to overlapping element IDs and visible citation offsets without exposing the parser.</summary>
public sealed class CitationAnchorSelection
{
    private readonly Dictionary<string, SourceElement> _elements = new( StringComparer.Ordinal );
    private readonly int _start;
    private readonly string _source;

    public CitationAnchorSelection( string source, int anchor, int active, CancellationToken ct = default )
    {
        _source = source;
        _start = Math.Min( anchor, active );
        var end = Math.Max( anchor, active );
        foreach ( var element in SourceXml.Read( source, ct ) )
        {
            if ( element.Start <= end && _start <= element.End && element.Id is { } id )
            {
                _elements.TryAdd( id, element );
            }
        }
    }

    /// <summary>Reads visible text in a source range, refusing offsets outside the source or inside markup.</summary>
    public static string? VisibleText( string source, int start, int end, CancellationToken ct = default )
    {
        if ( start < 0 || end < start || end > source.Length ||
             SourceXml.Read( source, ct ).Any( element => CitationLinks.InsideTag( element, start ) || CitationLinks.InsideTag( element, end ) ) )
            return null;

        return CitationLinks.Visible( source, start, end );
    }

    public bool Overlaps( string elementId ) => _elements.ContainsKey( elementId );

    /// <summary>Whether the earlier end of the selection is inside the resolved text, counting visible UTF-16 units.</summary>
    public bool StartsInside( CitationAnchorResolution location )
    {
        if ( location is not { Status: CitationAnchorStatus.Resolved, ElementId: { } id, Start: { } from, Length: { } length } ||
            !_elements.TryGetValue( id, out var element ) || _start < element.OpenEnd || _start > element.CloseStart )
            return false;

        var offset = CitationLinks.Visible( _source, element.OpenEnd, _start ).Length;
        return offset >= from && offset <= from + length;
    }
}
