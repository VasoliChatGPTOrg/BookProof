using System.Text;

namespace Vipl.BookProof.Preparation;

/// <summary>
/// The source of one resource while ordered changes rewrite it, kept as pieces of the original source and of the text
/// each change wrote; a change that deletes text leaves an empty piece where the text was. A later range is anchored in
/// the original when it reads only original text, and otherwise names the changes it reads. Replaying a chosen subset
/// finds each change by the characters it covers, which keep their origin while other changes move them.
/// </summary>
internal sealed class TransformedSource
{
    /// <summary>The change number of a piece that holds original source.</summary>
    private const int OriginalText = - 1;

    /// <summary>One source character by where it came from: an offset into the original or into one change's written text.</summary>
    internal readonly record struct Origin( int Change, int Offset );

    /// <summary>One change to the current source: the range it replaces and the change whose written text replaces it.</summary>
    internal readonly record struct Edit( int Start, int End, int Change );

    private readonly record struct Piece( int Change, int Offset, int Length );

    private enum Placement
    {
        Before, Inside, After
    }

    /// <summary>The XML-escaped text each change writes, by change number.</summary>
    private readonly IReadOnlyList<string> _written;

    private List<Piece> _pieces;
    private int[] _starts;

    internal string Original { get; }
    internal string Text { get; private set; }

    internal TransformedSource( string original, IReadOnlyList<string> written )
    {
        Original = original;
        Text = original;
        _written = written;
        _pieces = original.Length == 0 ? [] : [ new( OriginalText, 0, original.Length ) ];
        _starts = original.Length == 0 ? [] : [ 0 ];
    }

    /// <summary>Where the character at <paramref name="offset"/> of the current source came from.</summary>
    internal Origin At( int offset )
    {
        var index = PieceAt( offset );
        return new( _pieces[ index ].Change, _pieces[ index ].Offset + offset - _starts[ index ] );
    }

    /// <summary>
    /// The original range that a current range reads, or null with the changes it reads when a change wrote any of it or
    /// deleted text inside it.
    /// </summary>
    internal ( SourceTextRange? Original, ImmutableArray<int> Changes ) Classify( int start, int end )
    {
        var changes = new SortedSet<int>();
        var first = PieceAt( start );
        var next = _pieces[ first ].Offset + start - _starts[ first ];
        var contiguous = true;
        for ( var index = first; index < _pieces.Count && _starts[ index ] < end; index ++ )
        {
            var piece = _pieces[ index ];
            if ( piece.Change != OriginalText )
            {
                changes.Add( piece.Change );
                continue;
            }

            var offset = piece.Offset + Math.Max( start, _starts[ index ] ) - _starts[ index ];
            contiguous &= offset == next;
            next = piece.Offset + piece.Length;
        }

        return changes.Count == 0 && contiguous
            ? ( new SourceTextRange( _pieces[ first ].Offset + start - _starts[ first ], end - start ), [] )
            : ( null, [ .. changes ] );
    }

    /// <summary>Writes the edits, given in source order without overlaps, and keeps where every character came from.</summary>
    internal void Apply( IReadOnlyList<Edit> edits )
    {
        if ( edits.Count == 0 )
            return;
        var pieces = new List<Piece>( _pieces.Count + 2 * edits.Count );
        var next = 0;
        var written = false;
        foreach ( var ( piece, start ) in Cut( edits ) )
        {
            var keep = true;
            while ( next < edits.Count )
            {
                var placement = Place( piece, start, edits[ next ] );
                if ( placement == Placement.Before )
                    break;
                if ( !written )
                {
                    pieces.Add( Written( edits[ next ] ) );
                    written = true;
                }

                if ( placement == Placement.Inside )
                {
                    keep = false;
                    break;
                }

                next ++;
                written = false;
            }

            if ( keep )
            {
                pieces.Add( piece );
            }
        }

        for ( ; next < edits.Count; next ++ )
        {
            if ( !written )
            {
                pieces.Add( Written( edits[ next ] ) );
            }

            written = false;
        }

        Text = Splice( edits );
        _pieces = pieces;
        _starts = Starts( pieces );
    }

    /// <summary>The current offset of a character known by its origin, searching forward from the piece at <paramref name="piece"/>.</summary>
    internal int Locate( Origin origin, ref int piece )
    {
        for ( ; piece < _pieces.Count; piece ++ )
        {
            var candidate = _pieces[ piece ];
            if ( candidate.Change == origin.Change && origin.Offset >= candidate.Offset && origin.Offset < candidate.Offset + candidate.Length )
                return _starts[ piece ] + origin.Offset - candidate.Offset;
        }

        throw new InvalidOperationException( "A transform change is not in the source it was previewed on." );
    }

    /// <summary>The changes from the original source to the current one in original order, each described by the changes that wrote it.</summary>
    internal ImmutableArray<SourceCleanupChange> Changes( Func<IEnumerable<int>, string> describe )
    {
        var changes = ImmutableArray.CreateBuilder<SourceCleanupChange>();
        var origin = 0;
        var written = - 1;
        var writers = new List<int>();
        for ( var index = 0; index <= _pieces.Count; index ++ )
        {
            // A final empty original piece at the end of the original closes the last change.
            var piece = index < _pieces.Count ? _pieces[ index ] : new( OriginalText, Original.Length, 0 );
            var start = index < _pieces.Count ? _starts[ index ] : Text.Length;
            if ( piece.Change != OriginalText )
            {
                written = written < 0 ? start : written;
                writers.Add( piece.Change );
                continue;
            }

            if ( written >= 0 || piece.Offset != origin )
            {
                var from = written < 0 ? start : written;
                changes.Add( new( origin, piece.Offset - origin, Original[ origin .. piece.Offset ], Text[ from .. start ], describe( writers ) ) );
            }

            origin = piece.Offset + piece.Length;
            written = - 1;
            writers.Clear();
        }

        return changes.ToImmutable();
    }

    /// <summary>The non-empty piece holding the character at <paramref name="offset"/>: the last piece starting at or before it.</summary>
    private int PieceAt( int offset )
    {
        var low = 0;
        var high = _pieces.Count - 1;
        var found = - 1;
        while ( low <= high )
        {
            var middle = low + ( high - low ) / 2;
            if ( _starts[ middle ] <= offset )
            {
                found = middle;
                low = middle + 1;
            }
            else
            {
                high = middle - 1;
            }
        }

        return found;
    }

    /// <summary>The pieces with their current starts, cut at every edit boundary so each lies wholly before, inside or after an edit.</summary>
    private IEnumerable<( Piece Piece, int Start )> Cut( IReadOnlyList<Edit> edits )
    {
        var boundary = 0;
        for ( var index = 0; index < _pieces.Count; index ++ )
        {
            var piece = _pieces[ index ];
            var start = _starts[ index ];
            while ( boundary < 2 * edits.Count && Boundary( edits, boundary ) <= start )
            {
                boundary ++;
            }

            while ( boundary < 2 * edits.Count && Boundary( edits, boundary ) < start + piece.Length )
            {
                var length = Boundary( edits, boundary ) - start;
                yield return ( piece with
                {
                    Length = length
                }, start );
                piece = new( piece.Change, piece.Offset + length, piece.Length - length );
                start += length;
                boundary ++;
            }

            yield return ( piece, start );
        }
    }

    /// <summary>The edit boundaries in order: the start of the first edit, its end, the start of the second and so on.</summary>
    private static int Boundary( IReadOnlyList<Edit> edits, int index ) => index % 2 == 0 ? edits[ index / 2 ].Start : edits[ index / 2 ].End;

    /// <summary>
    /// Where a cut piece lies relative to an edit. An empty piece at the edit's start stays before the written text and one
    /// at its end after it, so a deletion next to a later change is not taken into it.
    /// </summary>
    private static Placement Place( Piece piece, int start, Edit edit )
    {
        if ( start + piece.Length <= edit.Start )
            return Placement.Before;
        return start >= edit.End ? Placement.After : Placement.Inside;
    }

    private Piece Written( Edit edit ) => new( edit.Change, 0, _written[ edit.Change ].Length );

    private string Splice( IReadOnlyList<Edit> edits )
    {
        var builder = new StringBuilder( Text.Length );
        var consumed = 0;
        foreach ( var edit in edits )
        {
            builder.Append( Text, consumed, edit.Start - consumed ).Append( _written[ edit.Change ] );
            consumed = edit.End;
        }

        return builder.Append( Text, consumed, Text.Length - consumed ).ToString();
    }

    private static int[] Starts( List<Piece> pieces )
    {
        var starts = new int[ pieces.Count ];
        var position = 0;
        for ( var index = 0; index < pieces.Count; index ++ )
        {
            starts[ index ] = position;
            position += pieces[ index ].Length;
        }

        return starts;
    }
}
