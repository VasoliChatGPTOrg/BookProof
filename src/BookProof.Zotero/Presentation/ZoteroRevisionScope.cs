using Vipl.BookProof.BookModel;

namespace Vipl.BookProof.Zotero.Presentation;

/// <summary>
/// The editing session and book revision a Zotero workflow started from. A workflow awaits the reader and the sources, so its result
/// applies only while the same session still shows the same revision and the workflow was not cancelled.
/// </summary>
internal sealed class ZoteroRevisionScope
{
    private readonly Func<EditingSession?> _currentSession;
    private readonly Book _revision;

    private ZoteroRevisionScope( Func<EditingSession?> currentSession, EditingSession session, Book revision )
    {
        _currentSession = currentSession;
        Session = session;
        _revision = revision;
    }

    public EditingSession Session { get; }

    /// <summary>The current session's open revision, or <see langword="null"/> when no book is open.</summary>
    public static ZoteroRevisionScope? Open( Func<EditingSession?> currentSession, CancellationToken ct )
    {
        ct.ThrowIfCancellationRequested();
        return currentSession() is { Project.After: { } revision } session ? new( currentSession, session, revision ) : null;
    }

    public bool IsCurrent( CancellationToken ct ) =>
        !ct.IsCancellationRequested && ReferenceEquals( Session, _currentSession() ) && ReferenceEquals( _revision, Session.Project.After );
}
