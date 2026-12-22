using TextEditor = AvaloniaEdit.TextEditor;

namespace Vipl.BookProof.EditorSurfaces;

/// <summary>Shares the editor surface and its layout lifetime without requiring the optional source editing commands.</summary>
public interface ILinkedEditorHost
{
    EditingSession Session { get; }
    DocumentViews Views { get; }
    bool Rendering { get; }
    SuppressionScope Restoring { get; }
    bool ScrollBlocked { get; }

    ( int Anchor, int Active ) Capture( TextEditor editor );

    void Restore( TextEditor editor, int anchor, int active );

    void Reveal( TextEditor editor );

    void UpdateLayout();

    void RefreshSelection();

    void Moved( BookSide side, bool code );

    void Store( ReadingPosition reading, EditorView renderer, bool logical );
}

/// <summary>Maps directional selections and viewport positions between Code and Design for the current draft.</summary>
public sealed partial class LinkedEditors( ILinkedEditorHost host )
{
    private EditingSession Session => host.Session;

    private WorkspaceState State => Session.Workspace;
}
