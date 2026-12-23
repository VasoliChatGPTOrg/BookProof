namespace Vipl.BookProof.DocumentSurfaces;

/// <summary>
/// The text columns of the continuous reading flow. Blocks fill a column down to the end of the band, which holds what the reading viewport shows inside the
/// paper's insets, then the next column in page progression, to its right or, for a book whose pages progress from the right (#618), to its
/// left; when every column of a band is full the next band starts one screen lower, so a reader turns from band to band (#434). A block taller than the
/// band keeps its column and makes that band taller, so no text is clipped and the reading order stays column by column.
/// </summary>
/// <param name="count">The columns set side by side; one column is the ordinary flow and needs no placement.</param>
/// <param name="band">The place of the first band: the text width that the columns share, and the height that every band has.</param>
/// <param name="gap">The space between two columns.</param>
/// <param name="blockGap">The space between two blocks of a column.</param>
/// <param name="bandGap">The space between two bands.</param>
/// <param name="rightToLeft">Whether the first column of a band is the rightmost one.</param>
public sealed class ReadingColumns( int count, Rect band, double gap, double blockGap, double bandGap, bool rightToLeft )
{
    private readonly List<double> _bands = [ band.Top ];
    private double _cursor = band.Top;
    private int _column;

    public int Count => count;

    public double ColumnWidth { get; } = ( band.Width - ( count - 1 ) * gap ) / count;

    /// <summary>The tops of the bands in reading order.</summary>
    public IReadOnlyList<double> Bands => _bands;

    /// <summary>The end of the last band, where the paper's bottom inset begins.</summary>
    public double Bottom { get; private set; } = band.Bottom;

    /// <summary>
    /// How many columns of at least <paramref name="minimumWidth"/> fit a text width: a fixed count yields to a narrow pane, and
    /// <see cref="DocumentPresentation.AutomaticColumns"/> takes as many columns of <paramref name="automaticWidth"/> as fit.
    /// </summary>
    public static int CountFor( int requested, double textWidth, double gap, double minimumWidth, double automaticWidth )
    {
        var fit = ( int ) Math.Floor( ( textWidth + gap ) / ( minimumWidth + gap ) );
        var wanted = requested == DocumentPresentation.AutomaticColumns ? ( int ) Math.Floor( ( textWidth + gap ) / ( automaticWidth + gap ) ) : requested;
        return Math.Clamp( Math.Min( wanted, fit ), 1, DocumentPresentation.MaximumColumns );
    }

    /// <summary>Places the next block of <paramref name="height"/> in reading order; one that <paramref name="opens"/> a column stands below no other block.</summary>
    public Rect Place( double height, bool opens = false )
    {
        if ( _cursor > _bands[ ^ 1 ] && ( opens || _cursor + height > _bands[ ^ 1 ] + band.Height ) )
        {
            OpenColumn();
        }

        var position = rightToLeft ? count - 1 - _column : _column;
        var placed = new Rect( band.Left + position * ( ColumnWidth + gap ), _cursor, ColumnWidth, height );
        _cursor += height + blockGap;
        Bottom = Math.Max( Bottom, placed.Bottom );
        return placed;
    }

    /// <summary>Goes on at the top of the next column, which after the last one of a band is the first one of a new band.</summary>
    private void OpenColumn()
    {
        _column = ( _column + 1 ) % count;
        if ( _column == 0 )
        {
            _bands.Add( Bottom + bandGap );
            Bottom = _bands[ ^ 1 ] + band.Height;
        }

        _cursor = _bands[ ^ 1 ];
    }
}
