using Vipl.BookProof.EpubNavigation;

namespace Vipl.BookProof.EpubStructure;

/// <summary>The structure of the revision with its valid drafts, as it was read at one moment (#463).</summary>
/// <param name="Session">The session that holds the revision and its drafts.</param>
/// <param name="Book">The revision with its drafts.</param>
/// <param name="Structure">The contents, the reading order and the files.</param>
/// <param name="References">The references between the files.</param>
/// <param name="Refusal">Why the draft of the package cannot be read, so that <paramref name="Book"/> is the applied revision; null when it can.</param>
internal sealed record StructureReading( EditingSession Session, Book Book, BookStructure Structure, BookReferences References, string? Refusal )
{
    public static async Task<StructureReading> ReadAsync( EditingSession session, Book revision, StructureReading? previous, CancellationToken ct )
    {
        try
        {
            return await Read( await session.ReadRevisionAsync( ct ), null );
        }
        catch ( InvalidDataException failure )
        {
            return await Read( revision, failure.Message );
        }

        Task<StructureReading> Read( Book book, string? refusal ) =>
            Task.Run( () => new StructureReading( session, book, BookStructure.Read( book ), BookReferences.Read( book, previous?.References, ct ), refusal ), ct );
    }

    /// <summary>Whether a place still stands where it was read. A location that names no place in its file only needs the file.</summary>
    public bool IsCurrent( DocumentLocation location ) => location.SourceOffset is null
        ? Session.Project.After?.FindResource( location.Path ) is not null
        : Session.StillHolds( location.Path, Book.GetResourceSource( location.Path ) );
}
