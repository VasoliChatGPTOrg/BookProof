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

    void UpdateLayout();

    void ShowStatus( string message );

    void SelectParagraph( SourceBuffer buffer, int index );

    /// <summary>A pane reads another place: it was scrolled there, or <paramref name="revealed"/> by a request for that place.</summary>
    void ReadingChanged( BookSide side, bool revealed );

    void CapturePanels();

    void CaptureCompanion();

    void RestoreCompanion();
}
