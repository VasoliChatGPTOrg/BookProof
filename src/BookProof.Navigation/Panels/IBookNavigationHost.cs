using Vipl.BookProof.UI.Diagnostics;

namespace Vipl.BookProof.Navigation;

/// <summary>Connects navigation panels to the current session, control registry and document host.</summary>
public interface IBookNavigationHost
{
    EditingSession Session { get; }
    EventWork Events { get; }
    bool Closed { get; }
    bool Rendering { get; }

    T Named<T>( string name, T control ) where T : Control;

    /// <summary>Opens a place, and tells whether the view shows it then.</summary>
    /// <param name="target">A document, a place in it, a heading or the viewport that a reader left.</param>
    /// <param name="mayRestore">Whether the request still holds when the document is open.</param>
    /// <param name="goes">Whether the reader goes there to read, so that the place goes to the top of the view.</param>
    Task<bool> OpenAsync( object target, Func<bool>? mayRestore = null, bool goes = false );

    /// <summary>Whether the reader has scrolled since the last jump, so that the viewport is the reading place and not the caret.</summary>
    bool IsReading( BookSide side );

    /// <summary>The viewport of a side as it stands now.</summary>
    ReadingPosition? Viewport( BookSide side );

    /// <summary>The paragraphs of a document in its current revision.</summary>
    DesignDocument Model( SourceBuffer buffer );

    void Report( Exception failure, string title );

    void HistoryChanged();
}
