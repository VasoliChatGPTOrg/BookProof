namespace Vipl.BookProof.Projection;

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
                switch ( merged )
                {
                    case { } previous when range.Start <= previous.Start + previous.Length:
                        merged = previous with
                        {
                            Length = Math.Max( previous.Start + previous.Length, range.Start + range.Length ) - previous.Start
                        };
                        continue;
                    case { } completed:
                        result.Add( completed );
                        break;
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
