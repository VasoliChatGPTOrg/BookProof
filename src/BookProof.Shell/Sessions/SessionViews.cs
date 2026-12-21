using Vipl.BookProof.Modules;

namespace Vipl.BookProof.Shell;

/// <summary>
/// The views one window keeps of whichever document it shows (#648, #661). Each window feature registers its own view
/// where the feature attaches, so the owner of the document replacement names no feature. Every document the window then
/// observes gets one new view from each registration, opened after the module participants and ended with them. A
/// feature that attaches while a document is already observed joins that document at once, so the order in which a
/// window attaches its features does not decide whether a view exists.
/// </summary>
public sealed class SessionViews( Func<SessionObservation?> current )
{
    private readonly List<Func<ISessionParticipant<EditingSession>>> _features = [];

    /// <summary>Registers a view that owns work or subscriptions for one document and releases them when it ends.</summary>
    public void Add( Func<ISessionParticipant<EditingSession>> create )
    {
        ArgumentNullException.ThrowIfNull( create );
        _features.Add( create );
        current()?.Open( create() );
    }

    /// <summary>
    /// Registers a feature whose state for the document stays with the window: each view only starts it, by resetting
    /// that state or connecting the window to a module participant of the new scope.
    /// </summary>
    public void Add( Action start )
    {
        ArgumentNullException.ThrowIfNull( start );
        Add( () => new StartedView( start ) );
    }

    /// <summary>Opens one new view of every registered feature in the observation of a document the window now shows.</summary>
    public void OpenIn( SessionObservation observation )
    {
        ArgumentNullException.ThrowIfNull( observation );
        foreach ( var create in _features.ToArray() )
        {
            observation.Open( create() );
        }
    }

    private sealed class StartedView( Action start ) : ISessionParticipant<EditingSession>
    {
        public void Activate( EditingSession session ) => start();

        public void OnChanged()
        {
        }

        public void Dispose()
        {
        }
    }
}
