namespace Vipl.BookProof.Projects;

internal sealed class TransactionHistory<T>( Func<T, IEnumerable<ImmutableArray<byte>>> assets, int limit, long byteLimit, Func<T, long>? metadataBytes = null )
{
    private readonly LinkedList<T> _undo = [], _redo = [];
    private readonly Dictionary<ImmutableArray<byte>, int> _references = [];

    public int Count => _undo.Count + _redo.Count;

    public int UndoCount => _undo.Count;

    public int RedoCount => _redo.Count;

    public long Bytes { get; private set; }
    public int Dropped { get; private set; }

    public bool CanUndo => _undo.Count > 0;

    public bool CanRedo => _redo.Count > 0;

    public void Clear()
    {
        _undo.Clear();
        _redo.Clear();
        _references.Clear();
        Bytes = 0;
        Dropped = 0;
    }

    public T Peek( bool redo ) => ( redo ? _redo : _undo ).Last!.Value;

    public void Push( T value )
    {
        foreach ( var item in _redo )
        {
            Track( item, false );
        }

        _redo.Clear();
        Add( _undo, value );
    }

    public void Move( T current, bool redo )
    {
        var from = redo ? _redo : _undo;
        Track( from.Last!.Value, false );
        from.RemoveLast();
        Add( redo ? _undo : _redo, current );
    }

    private void Add( LinkedList<T> target, T value )
    {
        target.AddLast( value );
        Track( value, true );
        while ( Count > 1 && ( Count > limit || Bytes > byteLimit ) )
        {
            var oldest = _undo.Count > _redo.Count ? _undo : _redo;
            if ( _undo.Count == _redo.Count )
            {
                oldest = ReferenceEquals( target, _undo ) ? _redo : _undo;
            }

            Track( oldest.First!.Value, false );
            oldest.RemoveFirst();
            Dropped ++;
        }
    }

    private void Track( T value, bool add )
    {
        var metadata = metadataBytes?.Invoke( value ) ?? 0;
        Bytes += add ? metadata : - metadata;
        foreach ( var bytes in assets( value ) )
        {
            var count = _references.GetValueOrDefault( bytes ) + ( add ? 1 : - 1 );
            if ( add && count == 1 )
            {
                Bytes += bytes.Length;
            }

            if ( count == 0 )
            {
                _references.Remove( bytes );
                Bytes -= bytes.Length;
            }
            else
            {
                _references[ bytes ] = count;
            }
        }
    }
}
