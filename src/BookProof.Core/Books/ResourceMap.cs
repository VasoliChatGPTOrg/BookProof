global using System.Collections.Immutable;
using System.Collections;

namespace BookProof.Core;

/// <summary>Versioned resources expose immutable bytes; replacing content is the mutation boundary.</summary>
public sealed class ResourceMap : IReadOnlyDictionary<string, ImmutableArray<byte>>
{
    private ImmutableDictionary<string, ImmutableArray<byte>> _items = ImmutableDictionary.Create<string, ImmutableArray<byte>>( StringComparer.Ordinal );

    public long Revision { get; private set; }

    public ImmutableArray<byte> this[ string key ]
    {
        get => _items[ key ];
        set
        {
            if ( value.IsDefault )
            {
                throw new ArgumentException( ErrorText.ResourceContentMustBeInitialized, nameof( value ) );
            }
            if ( _items.TryGetValue( key, out var current ) && current.AsSpan().SequenceEqual( value.AsSpan() ) )
                return;
            _items = _items.SetItem( key, value );
            Revision ++;
        }
    }

    public IEnumerable<string> Keys => _items.Keys;

    public IEnumerable<ImmutableArray<byte>> Values => _items.Values;

    public int Count => _items.Count;

    public ImmutableDictionary<string, ImmutableArray<byte>> Snapshot() => _items;

    public void Add( string key, ImmutableArray<byte> value )
    {
        if ( _items.ContainsKey( key ) )
        {
            throw new ArgumentException( ErrorText.Format( ErrorText.DuplicateResource, key ), nameof( key ) );
        }
        this[ key ] = value;
    }

    public bool Remove( string key )
    {
        if ( !_items.ContainsKey( key ) )
            return false;
        _items = _items.Remove( key );
        Revision ++;
        return true;
    }

    public void Clear()
    {
        if ( Count == 0 )
            return;
        _items = _items.Clear();
        Revision ++;
    }

    internal void ShareUnchanged( ImmutableDictionary<string, ImmutableArray<byte>> source )
    {
        var shared = source.ToBuilder();
        foreach ( var ( path, bytes ) in _items )
        {
            if ( !source.TryGetValue( path, out var original ) || !original.AsSpan().SequenceEqual( bytes.AsSpan() ) )
            {
                shared[ path ] = bytes;
            }
        }
        foreach ( var path in source.Keys.Where( path => !_items.ContainsKey( path ) ) )
        {
            shared.Remove( path );
        }
        _items = shared.ToImmutable();
    }

    public bool ContainsKey( string key ) => _items.ContainsKey( key );

    public bool TryGetValue( string key, out ImmutableArray<byte> value ) => _items.TryGetValue( key, out value );

    public IEnumerator<KeyValuePair<string, ImmutableArray<byte>>> GetEnumerator() => _items.GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
