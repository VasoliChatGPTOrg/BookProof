namespace Vipl.BookProof.Core;

internal readonly record struct ProjectedValue<T>( int Start, int Length, T Value );

internal static class ProjectedCoverage
{
    internal static ImmutableHashSet<ProjectedValue<T>> Merge<T>( IEnumerable<ProjectedValue<T>> ranges ) where T : notnull
    {
        var result = ImmutableHashSet.CreateBuilder<ProjectedValue<T>>();
        foreach ( var group in ranges.GroupBy( range => range.Value ) )
        {
            ProjectedValue<T>? merged = null;
            foreach ( var range in group.OrderBy( range => range.Start ) )
            {
                if ( merged is { } previous && range.Start <= previous.Start + previous.Length )
                {
                    merged = previous with
                    {
                        Length = Math.Max( previous.Start + previous.Length, range.Start + range.Length ) - previous.Start
                    };
                    continue;
                }

                if ( merged is { } completed )
                {
                    result.Add( completed );
                }

                merged = range;
            }

            if ( merged is { } last )
            {
                result.Add( last );
            }
        }

        return result.ToImmutable();
    }
}
