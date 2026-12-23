namespace Vipl.BookProof.References;

/// <summary>A project library and the exact revision that supplied a preview, even when SetBook retains the library.</summary>
internal sealed record CitationEditTarget( EditingSession Session, Book Revision, CitationLibrary Library )
{
    internal static CitationEditTarget? Capture( EditingSession? session ) =>
        session?.Project.After is { } revision ? new( session, revision, session.Project.Citations ) : null;

    internal bool IsCurrent => ReferenceEquals( Revision, Session.Project.After );

    internal bool LibraryIsCurrent => IsCurrent && ReferenceEquals( Library, Session.Project.Citations );
}
