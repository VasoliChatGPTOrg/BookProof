namespace Vipl.BookProof.App.Documents.Flow;

/// <summary>
/// The text columns of the continuous reading flow. Blocks fill a column down to the band height, which is the reading viewport's,
/// then the next column in page progression, to its right or, for a book whose pages progress from the right (#618), to its
/// left; when every column of a band is full the next band starts below it. A block taller than the
/// band keeps its column and makes that band taller, so no text is clipped and the reading order stays column by column.
/// </summary>
internal sealed class ReadingColumns
{
    private readonly double _left, _gap, _bandHeight, _blockGap;
    private readonly bool _rightToLeft;
    private double _bandTop, _cursor;
    private int _column;

    private ReadingColumns( int count, double left, double width, double gap, double top, double bandHeight, double blockGap, bool rightToLeft )
    {
        ( Count, _left, ColumnWidth, _gap, _bandHeight, _blockGap, _rightToLeft ) = ( count, left, width, gap, bandHeight, blockGap, rightToLeft );
        _bandTop = Bottom = _cursor = top;
    }

    /// <summary>Columns set side by side; one column is the ordinary flow.</summary>
    internal int Count { get; }

    internal double ColumnWidth { get; }

    /// <summary>The bottom of the last block placed, where the paper's bottom inset begins.</summary>
    internal double Bottom { get; private set; }

    /// <summary>
    /// How many columns of at least <paramref name="minimumWidth"/> fit a text width: a fixed count yields to a narrow pane, and
    /// <see cref="DocumentPresentation.AutomaticColumns"/> takes as many columns of <paramref name="automaticWidth"/> as fit.
    /// </summary>
    internal static int CountFor( int requested, double textWidth, double gap, double minimumWidth, double automaticWidth )
    {
        var fit = ( int ) Math.Floor( ( textWidth + gap ) / ( minimumWidth + gap ) );
        var wanted = requested == DocumentPresentation.AutomaticColumns ? ( int ) Math.Floor( ( textWidth + gap ) / ( automaticWidth + gap ) ) : requested;
        return Math.Clamp( Math.Min( wanted, fit ), 1, DocumentPresentation.MaximumColumns );
    }

    internal static ReadingColumns Start( int count, double left, double textWidth, double gap, double top, double bandHeight, double blockGap, bool rightToLeft ) =>
        new( count, left, count == 1 ? textWidth : ( textWidth - ( count - 1 ) * gap ) / count, gap, top, Math.Max( 1, bandHeight ), blockGap, rightToLeft );

    /// <summary>Places the next block of <paramref name="height"/> in reading order.</summary>
    internal Rect Place( double height )
    {
        if ( Count > 1 && _cursor > _bandTop && _cursor + height > _bandTop + _bandHeight )
        {
            _column ++;
            _cursor = _bandTop;
            if ( _column == Count )
            {
                _column = 0;
                _bandTop = _cursor = Bottom + _blockGap;
            }
        }

        var position = _rightToLeft ? Count - 1 - _column : _column;
        var placed = new Rect( _left + position * ( ColumnWidth + _gap ), _cursor, ColumnWidth, height );
        _cursor += height + _blockGap;
        Bottom = Math.Max( Bottom, placed.Bottom );
        return placed;
    }
}
