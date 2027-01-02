namespace Vipl.BookProof.Navigation;

/// <summary>
/// The places a reader went to, with a position in them: Back and Forward move the position, and going somewhere new
/// drops the places ahead of it. The oldest places are forgotten beyond <see cref="Capacity"/>.
/// </summary>
public sealed class NavigationHistory<T> where T : class
{
    public const int Capacity = 100;

    private readonly List<T> _places = [];
    private int _position = - 1;

    public bool CanGoBack => _position > 0;

    public bool CanGoForward => _position < _places.Count - 1;

    public T? Current => _position >= 0 ? _places[ _position ] : null;

    public int Count => _places.Count;

    /// <summary>Records a place the reader went to; going to the current place again records nothing.</summary>
    public void Visit( T place )
    {
        if ( Equals( Current, place ) )
            return;
        _places.RemoveRange( _position + 1, _places.Count - _position - 1 );
        _places.Add( place );
        if ( _places.Count > Capacity )
        {
            _places.RemoveAt( 0 );
        }
        _position = _places.Count - 1;
    }

    /// <summary>
    /// Puts the place that the reader really leaves in the place of the current one, because the reading went on from there. It opens an empty history, and it
    /// is dropped when it is the place before it once more.
    /// </summary>
    public void Leave( T place )
    {
        switch ( _position )
        {
            case < 0:
                Visit( place );
                break;
            case > 0 when Equals( _places[ _position - 1 ], place ):
                _places.RemoveAt( _position );
                _position --;
                break;
            default:
                _places[ _position ] = place;
                break;
        }
    }

    public T? Back() => CanGoBack ? _places[ -- _position ] : null;

    public T? Forward() => CanGoForward ? _places[ ++ _position ] : null;

    public void Clear()
    {
        _places.Clear();
        _position = - 1;
    }
}

/// <summary>
/// Where the reader has been (#414, #436). A jump to a chapter, a heading, a note, a page or a bookmark leaves the place that was being read behind: the exact
/// viewport when the reader had moved on from the last jump, otherwise the place that this jump led to. Back and Forward bring the places back.
/// </summary>
public sealed class ReadingHistory( IBookNavigationHost host )
{
    private readonly NavigationHistory<object> _places = new();
    private long _request;
    private bool _stepping;

    /// <summary>The view shows the place that a jump or a step led to.</summary>
    public event Action? Arrived;

    /// <summary>Opens a place and records it once the view shows it. A jump that fails, or that another one overtakes, leaves the history as it was.</summary>
    /// <param name="target">A document, a place in it or a heading.</param>
    /// <param name="mayRestore">Whether the request still holds when the document is open.</param>
    /// <param name="goes">Whether the place goes to the top of the view, or only as far as it must to be seen.</param>
    /// <returns>Whether the view shows the place.</returns>
    public Task<bool> GoAsync( object target, Func<bool>? mayRestore = null, bool goes = true ) => RecordAsync( target, () => host.OpenAsync( target, mayRestore, goes ) );

    /// <summary>Records a jump that its owner makes in its own way, such as the one to the text of a bookmark.</summary>
    public async Task<bool> RecordAsync( object target, Func<Task<bool>> jump )
    {
        // A step that is still on its way has already moved the position, so the jump goes on from there.
        var left = _stepping ? null : Here();
        var request = ++ _request;
        _stepping = false;
        if ( !await jump() )
            return false;
        if ( request != _request )
            return true;
        Leave( left );
        _places.Visit( target );
        host.HistoryChanged();
        Arrived?.Invoke();
        return true;
    }

    /// <summary>Goes to the previous or the next place. While a step is still on its way, the next one goes on from where it leads.</summary>
    public async Task StepAsync( bool back )
    {
        if ( !_stepping )
        {
            Leave( Here() );
        }

        if ( Step( back ) is not { } place )
            return;
        var request = ++ _request;
        var arrived = false;
        _stepping = true;
        try
        {
            arrived = await host.OpenAsync( place, goes: true );
        }
        finally
        {
            if ( request == _request )
            {
                _stepping = false;
                if ( !arrived )
                {
                    Step( !back );
                }
            }
        }

        if ( arrived && request == _request )
        {
            Arrived?.Invoke();
        }
    }

    /// <summary>Whether a view that stands at <paramref name="place"/> shows a target. The target does not know the paragraph that holds it.</summary>
    internal static bool Reaches( DocumentLocation target, DocumentLocation? place ) => place is not null && !IsUnnamed( place ) && place with
    {
        BlockIndex = target.BlockIndex
    } == target;

    /// <summary>Whether a scroll found only a paragraph without an identifier, which leads to no entry. The first one of a chapter stands for its beginning.</summary>
    internal static bool IsUnnamed( DocumentLocation place ) => place is { ElementId: null, SourceOffset: null, BlockIndex: > 0 };

    public string? Unavailable( bool back ) => back
        ? _places.CanGoBack ? null : NavigationText.NoEarlierContentsPlace
        : _places.CanGoForward ? null : NavigationText.NoLaterContentsPlace;

    /// <summary>Forgets the places of a book that is no longer being read.</summary>
    public void Clear()
    {
        _request ++;
        _stepping = false;
        _places.Clear();
        host.HistoryChanged();
    }

    private object? Step( bool back )
    {
        var place = back ? _places.Back() : _places.Forward();
        host.HistoryChanged();
        return place;
    }

    private void Leave( object? place )
    {
        if ( place is not null )
        {
            _places.Leave( place );
        }
    }

    /// <summary>The place that the last jump led to while the reader stays there, otherwise the viewport as it stands.</summary>
    private object? Here()
    {
        var state = host.Session.Workspace;
        var target = _places.Current switch
        {
            DocumentLocation location => location,
            ExplorerHeading heading => heading.Location,
            _ => null
        };
        var reached = state.ActivePath is { } path ? state.ViewFor( state.ActiveSide, path ).Position : null;
        return target is not null && !host.IsReading( state.ActiveSide ) && Reaches( target, reached ) ? _places.Current : host.Viewport( state.ActiveSide );
    }
}
