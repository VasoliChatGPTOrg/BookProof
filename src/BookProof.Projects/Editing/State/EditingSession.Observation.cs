namespace Vipl.BookProof.Projects;

/// <summary>The operation that raised a session notification. ProjectChanged covers other project edits.</summary>
public enum SessionChangeKind
{
    ProjectChanged,
    BookReplaced,
    DraftChanged,
    RevisionCommitted,
    SettingsChanged,
    HistoryChanged,
    Saved
}

/// <summary>Facts at publication time. A dispatcher may deliver them after another edit or save.</summary>
public sealed class SessionChangedEventArgs( SessionChangeKind kind, long version, bool dirty, BookSide? side, string? path ) : EventArgs
{
    public SessionChangeKind Kind { get; } = kind;
    public long Version { get; } = version;
    public bool Dirty { get; } = dirty;
    public BookSide? Side { get; } = side;
    public string? Path { get; } = path;
}

public sealed partial class EditingSession
{
    /// <summary>
    /// Deliver changes through the workspace dispatcher. Dispose on that dispatcher when the
    /// window closes or changes sessions, invalidating even the deliveries already in its queue.
    /// </summary>
    public IDisposable ObserveChanges( Action<Action> dispatch, Action<EditingSession> changed ) =>
        ObserveChanges( dispatch, ( session, _ ) => changed( session ) );

    /// <summary>Observe the cause and original version without taking another snapshot of the book.</summary>
    public IDisposable ObserveChanges( Action<Action> dispatch, Action<EditingSession, SessionChangedEventArgs> changed ) =>
        new ChangeSubscription( this, dispatch, changed );

    private void NotifyChange( SessionChangeKind kind, BookSide? side = null, string? path = null ) =>
        Changed?.Invoke( this, new SessionChangedEventArgs( kind, ChangeVersion, Dirty, side, path ) );

    private sealed class ChangeSubscription : IDisposable
    {
        private readonly EditingSession _session;
        private readonly Action<Action> _dispatch;
        private Action<EditingSession, SessionChangedEventArgs>? _changed;

        internal ChangeSubscription( EditingSession session, Action<Action> dispatch, Action<EditingSession, SessionChangedEventArgs> changed )
        {
            _session = session;
            _dispatch = dispatch;
            _changed = changed;
            session.Changed += Schedule;
        }

        public void Dispose()
        {
            if ( _changed is null )
                return;
            _changed = null;
            _session.Changed -= Schedule;
        }

        private void Schedule( object? sender, EventArgs args ) =>
            _dispatch( () => _changed?.Invoke( _session, ( SessionChangedEventArgs ) args ) );
    }
}
