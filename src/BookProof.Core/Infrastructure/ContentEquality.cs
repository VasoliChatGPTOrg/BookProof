namespace Vipl.BookProof.Core;

/// <summary>
/// Value equality for the immutable arrays that records hold. An ImmutableArray equals another only when both wrap the same
/// array, so a record whose equality means equal content compares and hashes its arrays through these members instead.
/// </summary>
internal static class ContentEquality
{
    /// <summary>Whether both arrays hold equal items in the same order; a default array equals only another default array.</summary>
    internal static bool Same<T>( ImmutableArray<T> left, ImmutableArray<T> right ) =>
        left.IsDefault || right.IsDefault ? left.IsDefault == right.IsDefault : left.SequenceEqual( right );

    /// <summary>A hash of the items in order, so arrays that <see cref="Same{T}"/> calls equal hash alike.</summary>
    internal static int Hash<T>( ImmutableArray<T> items )
    {
        var hash = new HashCode();
        if ( items.IsDefault )
            return hash.ToHashCode();
        foreach ( var item in items )
        {
            hash.Add( item );
        }

        return hash.ToHashCode();
    }
}
