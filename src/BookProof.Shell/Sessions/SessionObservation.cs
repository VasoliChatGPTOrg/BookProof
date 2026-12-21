using System.Collections.Immutable;
using Vipl.BookProof.Modules;

namespace Vipl.BookProof.Shell;

/// <summary>
/// Owns the module participants, the window's own views and the notification subscription of one document in one window.
/// </summary>
public sealed class SessionObservation : IDisposable
{
    private readonly IDisposable _subscription;
    private readonly EditingSession _session;
    private readonly Func<EditingSession, bool> _active;
    private readonly Action<SessionChangedEventArgs> _refresh;
    private ImmutableArray<ISessionParticipant<EditingSession>> _views = [];
    private long _delivery;
    private bool _disposed;

    public SessionScope<EditingSession> Participants { get; }

    public SessionObservation( EditingSession session, Func<EditingSession, SessionScope<EditingSession>> open, Action<Action> dispatch,
        Func<EditingSession, bool> active, Action<SessionChangedEventArgs> refresh )
    {
        _session = session;
        _active = active;
        _refresh = refresh;
        Participants = open( session );
        _subscription = session.ObserveChanges( dispatch, Deliver );
    }

    /// <summary>
    /// Starts a view the window keeps of this document beside the module participants (#648). The window opens it once the
    /// observation is reachable from it, so the view finds the participants of the same scope. It receives each change
    /// after them and ends once, with the observation and before them. A view offered after the end is ended unopened.
    /// </summary>
    public void Open( ISessionParticipant<EditingSession> view )
    {
        ArgumentNullException.ThrowIfNull( view );
        if ( _disposed )
        {
            view.Dispose();
            return;
        }

        _views = _views.Add( view );
        view.Activate( _session );
    }

    private void Deliver( EditingSession session, SessionChangedEventArgs change )
    {
        // Saving can supersede a queued edit without advancing the version.
        if ( !Current() )
            return;
        var delivery = ++ _delivery;
        Participants.OnChanged();
        foreach ( var view in _views )
        {
            if ( !Latest() )
                return;
            view.OnChanged();
        }

        // A participant can replace the document or publish another change inline, including a second save.
        if ( Latest() )
        {
            _refresh( change );
        }
        return;

        bool Latest() => delivery == _delivery && Current();

        bool Current() => !_disposed && _active( session ) && change.Version == session.ChangeVersion && change.Dirty == session.Dirty;
    }

    public void Dispose()
    {
        if ( _disposed )
            return;
        _disposed = true;
        _subscription.Dispose();
        try
        {
            foreach ( var view in _views )
            {
                view.Dispose();
            }
        }
        finally
        {
            Participants.Dispose();
        }
    }
}
