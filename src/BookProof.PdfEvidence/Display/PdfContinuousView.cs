using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media.Imaging;

namespace Vipl.BookProof.PdfEvidence;

/// <summary>
/// The pages of a scan stacked in one scrolling column. Every page has its final size from the start, so the scroll extent
/// and page positions never jump; only pages near the viewport hold a rendered raster, and pages that scroll far away release
/// theirs. The page under the reading line is the current page; scrolling by the reader reports it, moves by the window do not.
/// </summary>
public sealed class PdfContinuousView : IDisposable
{
    /// <summary>Pages this far beyond the viewport are rendered before they scroll into view.</summary>
    private const int OverscanPages = 1;

    /// <summary>Rendered pages farther than this from the viewport release their raster.</summary>
    private const int RetainedPages = 4;

    /// <summary>A reader is on the page under this share of the viewport height, measured from its top.</summary>
    private const double ReadingLine = .25;

    private readonly IReadOnlyList<Size> _pageSizes;
    private readonly Func<int, CancellationToken, Task<Bitmap?>> _render;
    private readonly PdfReferenceImage[] _images;
    private readonly Border[] _slots;
    private readonly Dictionary<int, CancellationTokenSource> _pending = [];
    /// <summary>The zoom the pages are sized for; zero until the constructor first sizes them.</summary>
    private double _zoom;
    private readonly SuppressionScope _moving = new();

    /// <summary>Where the window last moved the column, until the reader moves it from there.</summary>
    private Vector? _placed;
    private bool _disposed;
    private int _firstRetained = 1;
    private int _lastRetained;

    public ScrollViewer Viewport { get; }

    public int CurrentPage { get; private set; } = 1;

    /// <summary>Raised when the reader's scrolling brings another page under the reading line.</summary>
    public event Action<int>? PageChanged;

    /// <param name="pageSizes">Each page's size at zoom 1, in the units of its rendered raster.</param>
    /// <param name="gap">The space between neighboring pages, in device-independent pixels.</param>
    /// <param name="render">Renders a page's raster; the view owns and disposes what it returns.</param>
    public PdfContinuousView( IReadOnlyList<Size> pageSizes, double gap, Func<int, CancellationToken, Task<Bitmap?>> render )
    {
        _pageSizes = pageSizes;
        _render = render;
        _images = [ .. pageSizes.Select( ( _, index ) => new PdfReferenceImage
        {
            Stretch = Stretch.Uniform,
            Tag = index + 1
        } ) ];
        foreach ( var image in _images )
        {
            image.Bind( PdfReferenceImage.RegionBrushProperty, image.GetResourceObservable( "Studio.Accent" ) );
        }

        var column = new StackPanel
        {
            Spacing = gap,
            HorizontalAlignment = HorizontalAlignment.Center,
            Classes = { StudioClasses.Markers.PdfContinuous }
        };
        _slots = [ .. _images.Select( image => new Border
        {
            Child = image,
            Classes = { StudioClasses.PdfContinuousPage }
        } ) ];
        column.Children.AddRange( _slots );

        Viewport = new ScrollViewer
        {
            FlowDirection = FlowDirection.LeftToRight,
            Content = column,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto
        };
        Viewport.ScrollChanged += ( _, e ) =>
        {
            // The viewport reports a move by the window only with its next layout, when the move is over.
            var reader = !_moving.Suppressed && e.OffsetDelta != default && Viewport.Offset != _placed;
            if ( reader )
            {
                _placed = null;
            }

            Update( reader );
        };
        SetZoom( 1 );
    }

    public Size PageSize( int page ) => _pageSizes[ Math.Clamp( page, 1, _pageSizes.Count ) - 1 ];

    /// <summary>How far the viewport's top is into the current page, as a share of the page's height.</summary>
    public double FractionInPage => _slots.Length == 0 ? 0 :
        Math.Clamp( ( Viewport.Offset.Y - Slot( CurrentPage ).Y ) / Math.Max( 1, Slot( CurrentPage ).Height ), 0, 1 );

    /// <summary>A page's laid-out place in the column, including its frame.</summary>
    private Rect Slot( int page ) => _slots[ page - 1 ].Bounds;

    /// <summary>Sizes every page for the zoom and keeps the reader at the same place in the current page.</summary>
    public void SetZoom( double zoom )
    {
        if ( LayoutValue.Unchanged( _zoom, zoom ) && _slots.All( slot => slot.Bounds.Height > 0 ) )
            return;
        var page = CurrentPage;
        var fraction = FractionInPage;
        _zoom = zoom;
        for ( var index = 0; index < _pageSizes.Count; index ++ )
        {
            _images[ index ].Width = _pageSizes[ index ].Width * zoom;
            _images[ index ].Height = _pageSizes[ index ].Height * zoom;
        }

        ScrollToPage( page, fraction );
    }

    /// <summary>Shows a page with the given share of it above the viewport, without reporting a page change.</summary>
    public void ScrollToPage( int page, double fraction = 0 )
    {
        if ( _disposed || _pageSizes.Count == 0 )
            return;
        CurrentPage = Math.Clamp( page, 1, _pageSizes.Count );
        using ( _moving.Enter() )
        {
            Viewport.UpdateLayout();
            Viewport.Offset = new( Viewport.Offset.X, Slot( CurrentPage ).Y + Math.Clamp( fraction, 0, 1 ) * Slot( CurrentPage ).Height );
            _placed = Viewport.Offset;
        }
        Update( false );
    }

    /// <summary>Makes a page the current one without moving the column, before a motion brings it into view.</summary>
    public void ShowPage( int page ) => CurrentPage = Math.Clamp( page, 1, Math.Max( 1, _pageSizes.Count ) );

    /// <summary>The offset that shows a page with the given share of it above the viewport, within the scrollable range.</summary>
    public double OffsetOf( int page, double fraction = 0 )
    {
        Viewport.UpdateLayout();
        var slot = Slot( Math.Clamp( page, 1, _slots.Length ) );
        return Math.Clamp( slot.Y + Math.Clamp( fraction, 0, 1 ) * slot.Height, 0, Math.Max( 0, Viewport.Extent.Height - Viewport.Viewport.Height ) );
    }

    /// <summary>Moves the column for the window, without reporting a page change.</summary>
    public void MoveTo( double offset )
    {
        using ( _moving.Enter() )
        {
            Viewport.Offset = new( Viewport.Offset.X, offset );
            _placed = Viewport.Offset;
        }
        Update( false );
    }

    /// <summary>Marks the lines of a passage on one page and on no other.</summary>
    public void MarkPassage( int page, ImmutableArray<Rect> lines )
    {
        foreach ( var image in _images )
        {
            image.Passage = Equals( image.Tag, page ) ? lines : [];
        }
    }

    /// <summary>Brings a part of a page into view for the window, without reporting a page change.</summary>
    public void Reveal( int page, Rect fractions )
    {
        using ( _moving.Enter() )
        {
            _images[ page - 1 ].Reveal( fractions );
            _placed = Viewport.Offset;
        }

        Update( false );
    }

    /// <summary>Renders the pages around the viewport again, for example after the display colors change.</summary>
    public void RenderAgain()
    {
        ReleaseOutside( 1, 0 );

        Update( false );
    }

    private void Update( bool reader )
    {
        if ( _disposed || _slots.Length == 0 || Slot( _slots.Length ).Bottom <= 0 )
            return;
        var top = Viewport.Offset.Y;
        var height = Viewport.Viewport.Height > 0 ? Viewport.Viewport.Height : Viewport.Bounds.Height;
        var current = PageAt( top + height * ReadingLine );
        var first = PageAt( top );
        var last = PageAt( top + height );
        ReleaseOutside( Math.Max( 1, first - RetainedPages ), Math.Min( _images.Length, last + RetainedPages ) );
        for ( var page = Math.Max( 1, first - OverscanPages ); page <= Math.Min( _images.Length, last + OverscanPages ); page ++ )
        {
            Request( page );
        }

        // A move by the window keeps the page it asked for, even where the end of the column stops the scroll short of it.
        if ( !reader || current == CurrentPage )
            return;
        CurrentPage = current;
        PageChanged?.Invoke( current );
    }

    /// <summary>The page whose slot, including the gap after it, contains the vertical position.</summary>
    private int PageAt( double y )
    {
        var low = 1;
        var high = _slots.Length;
        while ( low < high )
        {
            var middle = ( low + high + 1 ) / 2;
            if ( Slot( middle ).Y <= y )
            {
                low = middle;
            }
            else
            {
                high = middle - 1;
            }
        }

        return low;
    }

    private void Request( int page )
    {
        if ( _images[ page - 1 ].Source is not null || _pending.ContainsKey( page ) )
            return;
        var work = new CancellationTokenSource();
        _pending[ page ] = work;
        _ = RenderAsync( page, work );
    }

    private async Task RenderAsync( int page, CancellationTokenSource work )
    {
        Bitmap? raster = null;
        try
        {
            raster = await _render( page, work.Token );
        }
        catch ( OperationCanceledException )
        {
        }
        finally
        {
            if ( _pending.GetValueOrDefault( page ) == work )
            {
                _pending.Remove( page );
            }

            work.Dispose();
        }

        if ( raster is null )
            return;
        if ( _disposed || work.IsCancellationRequested || _images[ page - 1 ].Source is not null )
        {
            raster.Dispose();
            return;
        }

        _images[ page - 1 ].Source = raster;
    }

    /// <summary>Only the previous viewport and its neighbors can own a raster or a request, even after a long jump.</summary>
    private void ReleaseOutside( int first, int last )
    {
        for ( var page = _firstRetained; page <= _lastRetained; page ++ )
        {
            if ( page < first || page > last )
            {
                Release( page );
            }
        }

        _firstRetained = first;
        _lastRetained = last;
    }

    private void Release( int page )
    {
        // RenderAsync owns each token source and disposes it when the render ends; releasing a page only cancels it.
        _pending.GetValueOrDefault( page )?.Cancel();
        _pending.Remove( page );

        if ( _images[ page - 1 ].Source is not IDisposable raster )
            return;
        _images[ page - 1 ].Source = null;
        raster.Dispose();
    }

    public void Dispose()
    {
        if ( _disposed )
            return;
        _disposed = true;
        ReleaseOutside( 1, 0 );
    }
}
