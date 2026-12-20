using Vipl.BookProof.UI.Diagnostics;

namespace Vipl.BookProof.Navigation;

/// <summary>Connects navigation panels to the current session, control registry and document host.</summary>
public interface IBookNavigationHost
{
    EditingSession Session { get; }
    EventWork Events { get; }
    bool IsClosed { get; }
    bool IsRendering { get; }

    T Named<T>( string name, T control ) where T : Control;

    Task OpenAsync( object target );

    void Report( Exception failure, string title );

    void HistoryChanged();
}
