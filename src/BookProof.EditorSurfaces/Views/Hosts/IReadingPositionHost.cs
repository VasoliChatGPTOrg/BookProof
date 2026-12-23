namespace Vipl.BookProof.EditorSurfaces;

/// <summary>Reads current presentation state and lets a companion view save its position without a PDF dependency.</summary>
public interface IReadingPositionHost
{
    EditingSession Session { get; }
    DocumentViews Views { get; }
    LinkedEditors Linked { get; }
    SuppressionScope Capturing { get; }
    SuppressionScope Restoring { get; }
    bool Rendering { get; }
    bool PdfFocused { get; }
    bool Closed { get; }

    /// <summary>Whether a click reads the book or draws on it now, so that it leaves a caret in a paragraph that nobody opened for typing (#440, #439).</summary>
    bool ClicksRead { get; }

    /// <summary>Whether the page of a side has moved since the caret or the last jump, so that the screen says where the reader is.</summary>
    bool IsReading( BookSide side );

    void UpdateLayout();

    void ShowStatus( string message );

    void SelectParagraph( SourceBuffer buffer, int index );

    /// <summary>A pane reads another place: it was scrolled there, or <paramref name="revealed"/> by a request for that place.</summary>
    void ReadingChanged( BookSide side, bool revealed );

    void CapturePanels();

    void CaptureCompanion();

    void RestoreCompanion();
}
