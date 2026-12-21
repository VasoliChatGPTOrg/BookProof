using Vipl.BookProof.Modules;

namespace Vipl.BookProof.Shell;

/// <summary>
/// The views one window keeps of whichever document it shows (#648, #661). Each window feature registers its own view
/// where the feature attaches, so the owner of the document replacement names no feature. Every document the window then
/// observes gets one new view from each registration, opened after the module participants and ended with them. A
/// feature that attaches while a document is already observed joins that document at once, so the order in which a
/// window attaches its features does not decide whether a view exists. A view also states what its feature does when
/// that document changes, so the owner of the change delivery names no feature either.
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
    /// Registers a feature whose state for the document stays with the window: each view starts it, by resetting that
    /// state or connecting the window to a module participant of the new scope, and tells it of each change of that
    /// document that is still the latest one.
    /// </summary>
    public void Add( Action start, Action? changed = null )
    {
        ArgumentNullException.ThrowIfNull( start );
        Add( () => new WindowView( start, changed ) );
    }

    /// <summary>Registers a feature that keeps nothing for the document and only follows its changes.</summary>
    public void OnChange( Action changed )
    {
        ArgumentNullException.ThrowIfNull( changed );
        Add( () => new WindowView( null, changed ) );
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

    private sealed class WindowView( Action? start, Action? changed ) : ISessionParticipant<EditingSession>
    {
        public void Activate( EditingSession session ) => start?.Invoke();

        public void OnChanged() => changed?.Invoke();

        public void Dispose()
        {
        }
    }
}
