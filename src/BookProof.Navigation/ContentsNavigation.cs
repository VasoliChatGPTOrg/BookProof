using System.Text.RegularExpressions;
using Vipl.BookProof.EpubNavigation;

namespace Vipl.BookProof.Navigation;

/// <summary>
/// Reading-contents rules that do not depend on a view: which entries a filter keeps, the path of ancestors to an
/// entry, the entry a document stands under and the entries whose target element is missing.
/// </summary>
public static partial class ContentsNavigation
{
    [ GeneratedRegex( """\bid\s*=\s*(["'])(.*?)\1""", RegexOptions.Singleline ) ]
    private static partial Regex IdAttribute();

    /// <summary>The entries above an entry, outermost first, ending with the entry itself.</summary>
    public static ImmutableArray<int> Breadcrumb( IReadOnlyList<ContentsEntry> entries, int index )
    {
        if ( index < 0 || index >= entries.Count )
            return [];
        var path = new List<int> { index };
        var depth = entries[ index ].Depth;
        for ( var above = index - 1; above >= 0 && depth > 0; above -- )
        {
            if ( entries[ above ].Depth >= depth )
                continue;
            depth = entries[ above ].Depth;
            path.Add( above );
        }

        path.Reverse();
        return [ .. path ];
    }

    /// <summary>
    /// The entries a filter shows, in order: every entry whose label contains the filter and the ancestors that lead to
    /// it, so a match is never shown without its place in the book. An empty filter shows every entry.
    /// </summary>
    public static ImmutableArray<int> Filter( IReadOnlyList<ContentsEntry> entries, string? filter )
    {
        if ( string.IsNullOrWhiteSpace( filter ) )
            return [ .. Enumerable.Range( 0, entries.Count ) ];
        var wanted = filter.Trim();
        var shown = new SortedSet<int>();
        for ( var index = 0; index < entries.Count; index ++ )
        {
            if ( entries[ index ].Label.Contains( wanted, StringComparison.OrdinalIgnoreCase ) )
            {
                shown.UnionWith( Breadcrumb( entries, index ) );
            }
        }
        return [ .. shown ];
    }

    /// <summary>
    /// The entry a reading place stands under: among the entries of the document, the last heading at or before the
    /// place, otherwise the document's first entry. Entries with the same label are told apart by their place.
    /// </summary>
    public static int Current( IReadOnlyList<ContentsEntry> entries, string? path, int? offset )
    {
        var current = - 1;
        for ( var index = 0; index < entries.Count; index ++ )
        {
            if ( entries[ index ].Path != path )
                continue;
            if ( current < 0 || offset is { } place && entries[ index ].SourceOffset is { } heading && heading <= place )
            {
                current = index;
            }
        }
        return current;
    }

    /// <summary>The entry that leads to exactly this place, or -1 when the contents do not list it.</summary>
    public static int Find( IReadOnlyList<ContentsEntry> entries, string path, string? elementId, int? offset )
    {
        for ( var index = 0; index < entries.Count; index ++ )
        {
            if ( entries[ index ].Path == path && entries[ index ].ElementId == elementId && entries[ index ].SourceOffset == offset )
                return index;
        }
        return - 1;
    }

    /// <summary>The entries that name an element their document does not have; <paramref name="source"/> reads a document.</summary>
    public static ImmutableHashSet<int> MissingAnchors( IReadOnlyList<ContentsEntry> entries, Func<string, string> source )
    {
        var ids = new Dictionary<string, HashSet<string>>( StringComparer.Ordinal );
        var missing = ImmutableHashSet.CreateBuilder<int>();
        for ( var index = 0; index < entries.Count; index ++ )
        {
            if ( entries[ index ].ElementId is not { } id )
                continue;
            if ( !ids.TryGetValue( entries[ index ].Path, out var known ) )
            {
                ids[ entries[ index ].Path ] = known = [ .. IdAttribute().Matches( source( entries[ index ].Path ) ).Select( match => match.Groups[ 2 ].Value ) ];
            }
            if ( !known.Contains( id ) )
            {
                missing.Add( index );
            }
        }
        return missing.ToImmutable();
    }
}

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

    public T? Back() => CanGoBack ? _places[ -- _position ] : null;

    public T? Forward() => CanGoForward ? _places[ ++ _position ] : null;

    public void Clear()
    {
        _places.Clear();
        _position = - 1;
    }
}
