using Vipl.BookProof.Core;
using Vipl.BookProof.Modules;

namespace Vipl.BookProof.Shell;

/// <summary>Owns the module participants and notification subscription of one document in one window.</summary>
public sealed class SessionObservation : IDisposable
{
    private readonly IDisposable _subscription;
    private readonly Func<EditingSession, bool> _active;
    private readonly Action<SessionChangedEventArgs> _refresh;
    private long _delivery;
    private bool _disposed;

    public SessionScope<EditingSession> Participants { get; }

    public SessionObservation( EditingSession session, Func<EditingSession, SessionScope<EditingSession>> open, Action<Action> dispatch,
        Func<EditingSession, bool> active, Action<SessionChangedEventArgs> refresh )
    {
        _active = active;
        _refresh = refresh;
        Participants = open( session );
        _subscription = session.ObserveChanges( dispatch, Deliver );
    }

    private void Deliver( EditingSession session, SessionChangedEventArgs change )
    {
        // Saving can supersede a queued edit without advancing the version.
        if ( !Current() )
            return;
        var delivery = ++ _delivery;
        Participants.OnChanged();
        // A participant can replace the document or publish another change inline, including a second save.
        if ( delivery == _delivery && Current() )
        {
            _refresh( change );
        }
        return;

        bool Current() => !_disposed && _active( session ) && change.Version == session.ChangeVersion && change.Dirty == session.Dirty;
    }

    public void Dispose()
    {
        if ( _disposed )
            return;
        _disposed = true;
        _subscription.Dispose();
        Participants.Dispose();
    }
}
