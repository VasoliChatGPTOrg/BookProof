using NativeCodeEditor = AvaloniaEdit.TextEditor;

namespace Vipl.BookProof.EditorSurfaces;

/// <summary>The live session, controls and view lifetime supplied by a document host.</summary>
public interface IDocumentSplitHost
{
    EditingSession Session { get; }
    DocumentViews Views { get; }
    LinkedEditors Linked { get; }
    EventWork Events { get; }

    /// <summary>Waits until a preview may follow the typing.</summary>
    Task WaitForPauseAsync( CancellationToken cancellation );

    Button CloseButton();

    NativeCodeEditor CreateCodeView( SourceBuffer buffer, Action<Action> releaseWith );

    /// <summary>The pages of a document for reading, as the pane draws them, and what keeps their deferred paragraphs up to date.</summary>
    ( ScrollViewer Design, IDisposable? Viewport ) DrawDesign( RenderedDesignDocument document );

    /// <summary>Makes the document that the reader works in the active one.</summary>
    void ActivateBookSource( BookSide side, string path );

    /// <summary>Gives the keyboard to the first view when the pane is built.</summary>
    void FocusDocument();

    void Refresh();
}
