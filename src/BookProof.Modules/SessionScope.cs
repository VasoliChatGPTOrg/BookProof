using Microsoft.Extensions.DependencyInjection;

namespace Vipl.BookProof.Modules;

/// <summary>
/// Register once per document with AddScoped. Activation and changes run on the host dispatcher.
/// Each participant owns its work until the scope ends and must be independent of notification order.
/// </summary>
public interface ISessionParticipant<in TSession> : IDisposable
{
    void Activate( TSession session );

    void OnChanged();
}

/// <summary>One view of a document. Even a window adopting the same session starts a fresh scope.</summary>
public sealed class SessionScope<TSession> : IDisposable where TSession : class
{
    private readonly IServiceScope _scope;
    private readonly ISessionParticipant<TSession>[] _participants;
    private long _notification;
    private bool _disposed;

    public SessionScope( IServiceScopeFactory factory, TSession session )
    {
        ArgumentNullException.ThrowIfNull( factory );
        ArgumentNullException.ThrowIfNull( session );
        _scope = factory.CreateScope();
        try
        {
            _participants = [ .. _scope.ServiceProvider.GetServices<ISessionParticipant<TSession>>() ];
            foreach ( var participant in _participants )
            {
                participant.Activate( session );
            }
        }
        catch ( Exception activationFailure )
        {
            WorkspaceLifetime.Release( _scope, null, activationFailure );
            throw;
        }
    }

    /// <summary>Connect the view to an optional contribution without exposing the service provider.</summary>
    public TParticipant? Find<TParticipant>() where TParticipant : class, ISessionParticipant<TSession>
        => _disposed ? null : _participants.OfType<TParticipant>().SingleOrDefault();

    public void OnChanged()
    {
        var notification = ++ _notification;
        foreach ( var participant in _participants )
        {
            // A nested edit already notified later participants of the latest state.
            if ( _disposed || notification != _notification )
                return;
            participant.OnChanged();
        }
    }

    public void Dispose()
    {
        if ( _disposed )
            return;
        _disposed = true;
        _scope.Dispose();
    }
}
