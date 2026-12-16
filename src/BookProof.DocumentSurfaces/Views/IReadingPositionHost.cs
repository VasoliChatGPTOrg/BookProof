namespace Vipl.BookProof.DocumentSurfaces;

/// <summary>Reads current presentation state and lets a companion view save its position without a PDF dependency.</summary>
public interface IReadingPositionHost
{
    EditingSession Session { get; }
    DocumentViews Views { get; }
    LinkedEditors Linked { get; }
    SuppressionScope Capturing { get; }
    bool Restoring { get; }
    bool Rendering { get; }
    bool PdfFocused { get; }
    bool Closed { get; }
    bool FocusDocument { get; }

    void UpdateLayout();

    void ReadingChanged( BookSide side );

    void CapturePanels();

    void CaptureCompanion();

    void RestoreCompanion();
}
