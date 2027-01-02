using System.Text.RegularExpressions;
using Vipl.BookProof.EpubNavigation;

namespace Vipl.BookProof.Navigation;

/// <summary>
/// Reading-contents rules that do not depend on a view: which entries a filter keeps, the path of ancestors to an
/// entry, the entry a document stands under and the entries whose target is missing.
/// </summary>
public static partial class ContentsNavigation
{
    [ GeneratedRegex( """(?<![\w:.-])id\s*=\s*(["'])(.*?)\1""", RegexOptions.Singleline ) ]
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

    /// <summary>Whether entries stand below an entry.</summary>
    public static bool HasBranch( IReadOnlyList<ContentsEntry> entries, int index ) => index + 1 < entries.Count && entries[ index + 1 ].Depth > entries[ index ].Depth;

    /// <summary>The entries that no folded branch hides, in order.</summary>
    public static ImmutableArray<int> Open( IReadOnlyList<ContentsEntry> entries, Func<int, bool> folded )
    {
        var open = ImmutableArray.CreateBuilder<int>( entries.Count );
        var hidden = int.MaxValue;
        for ( var index = 0; index < entries.Count; index ++ )
        {
            if ( entries[ index ].Depth > hidden )
                continue;
            open.Add( index );
            hidden = folded( index ) ? entries[ index ].Depth : int.MaxValue;
        }
        return open.ToImmutable();
    }

    /// <summary>
    /// The entry a reading place stands under: among the entries of the document, the last one that begins at or before
    /// the place, otherwise the document's first entry. Entries with the same label are told apart by their place.
    /// </summary>
    /// <param name="entries">The contents in their order.</param>
    /// <param name="path">The document that holds the place.</param>
    /// <param name="place">The place in the document; without one the document as a whole is meant.</param>
    /// <param name="start">Where an entry begins, in the measure of the place, unless its document does not have it.</param>
    public static int Current( IReadOnlyList<ContentsEntry> entries, string? path, int? place, Func<int, int?> start )
    {
        var ( current, nearest ) = ( - 1, int.MinValue );
        for ( var index = 0; index < entries.Count; index ++ )
        {
            if ( entries[ index ].Path != path )
                continue;
            if ( place is { } reached && start( index ) is { } begins && begins <= reached && begins >= nearest )
            {
                ( current, nearest ) = ( index, begins );
            }
            else if ( current < 0 )
            {
                current = index;
            }
        }
        return current;
    }

    /// <summary>
    /// The entry that a document without an entry belongs to, such as the second part of a divided chapter: the last one of the
    /// nearest earlier document that the contents name, or -1 before all of them and outside the reading order.
    /// </summary>
    public static int Before( IReadOnlyList<ContentsEntry> entries, IReadOnlyList<string> documents, string path )
    {
        foreach ( var earlier in documents.TakeWhile( document => document != path ).Reverse() )
        {
            for ( var index = documents.Contains( path ) ? entries.Count - 1 : - 1; index >= 0; index -- )
            {
                if ( entries[ index ].Path == earlier )
                    return index;
            }
        }
        return - 1;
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

    /// <summary>The entries that name a document the book does not have, or an element that their document does not have.</summary>
    /// <param name="entries">The contents in their order.</param>
    /// <param name="source">Reads a document, or gives null when the book does not have it.</param>
    public static ImmutableHashSet<int> MissingTargets( IReadOnlyList<ContentsEntry> entries, Func<string, string?> source )
    {
        var ids = new Dictionary<string, HashSet<string>?>( StringComparer.Ordinal );
        var missing = ImmutableHashSet.CreateBuilder<int>();
        for ( var index = 0; index < entries.Count; index ++ )
        {
            if ( !ids.TryGetValue( entries[ index ].Path, out var known ) )
            {
                ids[ entries[ index ].Path ] = known = source( entries[ index ].Path ) is { } text ? [ .. IdAttribute().Matches( text ).Select( match => match.Groups[ 2 ].Value ) ] : null;
            }
            if ( known is null || entries[ index ].ElementId is { } id && !known.Contains( id ) )
            {
                missing.Add( index );
            }
        }
        return missing.ToImmutable();
    }
}
