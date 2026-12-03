using System.Numerics;

namespace Vipl.BookProof.App.Diagnostics;

/// <summary>A recovered error's report and how often the same failure recurred in this process.</summary>
internal sealed class RepeatedError( Exception first, string origin, string path, DateTimeOffset firstOccurrence )
{
    internal Exception First { get; } = first;
    internal string Origin { get; } = origin;
    internal string Path { get; } = path;
    internal DateTimeOffset FirstOccurrence { get; } = firstOccurrence;
    internal DateTimeOffset LastOccurrence { get; private set; } = firstOccurrence;
    internal int Count { get; private set; } = 1;
    internal int WrittenCount { get; private set; } = 1;

    internal ReportOccurrences Occurrences => new( Count, FirstOccurrence, LastOccurrence );

    internal bool HasUnwrittenOccurrences => Count > WrittenCount;

    /// <summary>Counts one more occurrence; true when the count reached a power of two and the report should be rewritten.</summary>
    internal bool Recur( DateTimeOffset now )
    {
        Count ++;
        LastOccurrence = now;
        return BitOperations.IsPow2( Count );
    }

    internal void Written( int count ) => WrittenCount = count;
}

/// <summary>
/// Groups recovered errors by origin and complete exception text. A failure that every scroll or refresh repeats keeps one
/// report whose occurrence count grows. The report is rewritten when its count reaches a power of two and at process exit,
/// so N repetitions cost about log2(N) flushed writes instead of N report files. Distinct failures keep their own reports.
/// </summary>
internal sealed class RepeatedErrorReports
{
    private readonly Dictionary<( string Origin, string Signature ), RepeatedError> _errors = [];

    /// <summary>The report of an earlier identical failure, unless that report has been removed since.</summary>
    internal RepeatedError? Find( string origin, string signature ) =>
        _errors.TryGetValue( ( origin, signature ), out var repeated ) && File.Exists( repeated.Path ) ? repeated : null;

    internal void Add( string signature, RepeatedError error ) => _errors[ ( error.Origin, signature ) ] = error;

    internal IReadOnlyList<RepeatedError> Unwritten => [ .. _errors.Values.Where( error => error.HasUnwrittenOccurrences ) ];
}
