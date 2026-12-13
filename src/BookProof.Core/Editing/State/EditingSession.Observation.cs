namespace Vipl.BookProof.Core;

public sealed partial class EditingSession
{
    /// <summary>
    /// Deliver changes through the workspace dispatcher. Dispose on that dispatcher when the
    /// window closes or changes sessions, invalidating even the deliveries already in its queue.
    /// </summary>
    public IDisposable ObserveChanges( Action<Action> dispatch, Action<EditingSession> changed ) => new ChangeSubscription( this, dispatch, changed );

    private sealed class ChangeSubscription : IDisposable
    {
        private readonly EditingSession _session;
        private readonly Action<Action> _dispatch;
        private Action<EditingSession>? _changed;

        internal ChangeSubscription( EditingSession session, Action<Action> dispatch, Action<EditingSession> changed )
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

        private void Schedule( object? sender, EventArgs args ) => _dispatch( Deliver );

        private void Deliver() => _changed?.Invoke( _session );
    }
}
