namespace Vipl.BookProof.Projects;

/// <summary>
/// Numbers the steps of a session in the order in which they were made. Every draft keeps its own history beside the one of the book, and Undo has to know
/// whether a mark of the reader was made before or after the last edit of the text (#439).
/// </summary>
internal sealed class HistoryClock
{
    private long _last;

    internal long Next() => ++ _last;
}
