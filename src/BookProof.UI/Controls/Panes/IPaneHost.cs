namespace Vipl.BookProof.UI.Controls;

/// <summary>What a docked pane asks of the workspace that shows it.</summary>
public interface IPaneHost
{
    EventWork Events { get; }

    /// <summary>Waits until typing has paused, so that a pane is not read again for every key.</summary>
    Task WaitForPauseAsync( CancellationToken cancellation );

    bool Available( string command );

    void StartCommand( string id );
}
