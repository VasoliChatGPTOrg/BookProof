using System.Collections;

namespace BookProof.Core;

public sealed class ResourceMap:IDictionary<string, byte[ ]>, IReadOnlyDictionary<string, byte[ ]>
{
    private readonly Dictionary<string, byte[ ]> _items = new( StringComparer.Ordinal );
    public long Revision
    {
        get; private set;
    }
    public byte[ ] this[ string key ]
    {
        get=>_items[ key ]; set
        {
            _items[ key ] = value;
            Revision ++;
        }
    }
    public ICollection<string> Keys=>_items.Keys;
    public ICollection<byte[ ]> Values=>_items.Values;
    IEnumerable<string> IReadOnlyDictionary<string, byte[ ]>.Keys=>Keys;
    IEnumerable<byte[ ]> IReadOnlyDictionary<string, byte[ ]>.Values=>Values;
    public int Count=>_items.Count;
    public bool IsReadOnly=>false;
    public void Add( string key, byte[ ] value )
    {
        _items.Add( key, value );
        Revision ++;
    }
    public bool Remove( string key )
    {
        if ( ! _items.Remove( key ) )
            return false;
        Revision ++;
        return true;
    }
    public void Clear( )
    {
        if ( Count == 0 )
            return;
        _items.Clear( );
        Revision ++;
    }
    public bool ContainsKey( string key )=>_items.ContainsKey( key );
    public bool TryGetValue( string key, out byte[ ] value )=>_items.TryGetValue( key, out value ! );
    public void Add( KeyValuePair<string, byte[ ]> item )=>Add( item.Key, item.Value );
    public bool Contains( KeyValuePair<string, byte[ ]> item )=>( ( ICollection<KeyValuePair<string, byte[ ]>> ) _items ).Contains( item );
    public bool Remove( KeyValuePair<string, byte[ ]> item )=>Contains( item ) && Remove( item.Key );
    public void CopyTo( KeyValuePair<string, byte[ ]>[ ] array, int index )=>( ( ICollection<KeyValuePair<string, byte[ ]>> ) _items ).CopyTo( array, index );
    public IEnumerator<KeyValuePair<string, byte[ ]>> GetEnumerator( )=>_items.GetEnumerator( );
    IEnumerator IEnumerable.GetEnumerator( )=>GetEnumerator( );
}
