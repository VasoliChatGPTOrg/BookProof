using NativeCodeEditor = AvaloniaEdit.TextEditor;

namespace Vipl.BookProof.DocumentSurfaces;

/// <summary>The live session, controls and view lifetime supplied by a document host.</summary>
public interface IDocumentSplitHost
{
    EditingSession Session { get; }
    DocumentViews Views { get; }

    Button CloseButton();

    NativeCodeEditor CreateCodeView( SourceBuffer buffer, Action<Action> releaseWith );

    DesignTextRenderer RendererFor( BookSide side );

    void Refresh();
}
