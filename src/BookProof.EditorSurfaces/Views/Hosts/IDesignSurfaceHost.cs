using AngleSharp.Dom;

namespace Vipl.BookProof.EditorSurfaces;

/// <summary>What a plain click on a word of the book does instead of opening its paragraph for typing, and how the paragraph says so (#440).</summary>
public sealed record WordClick( string Help, Action Answer );

/// <summary>Live services supplied by the current document host. Reopening a book can replace the session.</summary>
public interface IDesignSurfaceHost
{
    Control Theme { get; }
    EditingSession Session { get; }
    DocumentViews Views { get; }
    EventWork Events { get; }
    ReadingPreferences Reading { get; }
    Comparison? LiveComparison { get; }
    UniformComparison? ActiveUniformComparison { get; }
    LinkedEditors Linked { get; }
    DesignInkController InkInput { get; }
    DesignRangeController DesignRanges { get; }
    DesignViewOptions Options { get; }
    bool Closed { get; }
    bool Rendering { get; }
    SuppressionScope Restoring { get; }
    string CopyShortcut { get; }

    void QueueUniformComparisonWidth();

    void QueueViewportReading( BookSide side, EditorView renderer );

    void AttachTouchZoom( Control surface );

    void ActivateRenderedSubview( BookSide side, string path, EditorView renderer );

    TextBlock ResourceBoundary( SourceBuffer buffer );

    void ActivateBookSource( BookSide side, string path );

    Task SetActiveEditorAsync( EditorView editor );

    void NavigateToBookLocation( DocumentLocation location, SourceBuffer buffer );

    void UpdateDocumentStatus();

    void SelectParagraph( SourceBuffer buffer, int index );

    void AttachDraftHistory( Control control, SourceBuffer buffer, EditorView renderer );

    void AttachAutocorrect( DesignParagraphTextBox editor, SourceBuffer buffer, IElement element );

    void AttachDesignDraftMenu( TextBox edit, SourceBuffer buffer );

    void ActivateEditor( TextBox editor );

    void ShowStatus( string message );

    /// <summary>
    /// The labels a module places in the buffer's text as Design shows it now (#686); none unless a host supplies them. A host returns
    /// none for a text whose offsets it cannot vouch for, such as a draft.
    /// </summary>
    IReadOnlyList<SourceMark> SourceMarks( SourceBuffer buffer ) => [];

    /// <summary>The answer to a click on a word now; none unless a host supplies one.</summary>
    WordClick? WordClick => null;
}
