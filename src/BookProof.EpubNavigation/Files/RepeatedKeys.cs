namespace Vipl.BookProof.EpubNavigation;

/// <summary>Finds the trimmed keys that more than one item of a list uses, for editors that refuse repeated names or targets.</summary>
public static class RepeatedKeys
{
    public static HashSet<string> Of<T>( IEnumerable<T> items, Func<T, string> key ) => items
        .GroupBy( item => key( item ).Trim(), StringComparer.Ordinal )
        .Where( group => group.Count() > 1 )
        .Select( group => group.Key )
        .ToHashSet( StringComparer.Ordinal );
}
