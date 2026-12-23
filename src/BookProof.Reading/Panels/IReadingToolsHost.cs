namespace Vipl.BookProof.Reading;

/// <summary>A read-only range in the source corresponding to the current reading surface.</summary>
public readonly record struct ReadingSelection( SourceBuffer Buffer, string Text, int Anchor, int Active );

/// <summary>Reading tools share the session and the reader's selection without requiring an editable surface.</summary>
public interface IReadingToolsHost
{
    EditingSession Session { get; }
    SessionScope<EditingSession>? Scope { get; }
    SourceBuffer? ActiveBuffer { get; }
    bool Closed { get; }
    bool UsesCode { get; }
    INameScope Names { get; }

    /// <summary>The place that is being read: the first whole line on the screen once the page has moved, otherwise the caret or the place of the last jump.</summary>
    ( SourceBuffer Buffer, int Offset )? Place { get; }

    /// <summary>Whether the last lines of the book stand on the screen.</summary>
    bool ShowsEnd { get; }

    ReadingSelection Peek();

    /// <summary>Whether the reader sees a selection: marked text, or the caret of an editor.</summary>
    bool Shows( ReadingSelection marked );

    bool HasEditor( SourceBuffer buffer );

    Button Command( string id, string caption, string icon );

    void StartCommand( string id );

    void UpdateContentCommands();

    void ShowStatus( string message );

    Task<string?> RenameAsync( BookBookmark bookmark );

    Task<AnnotationNoteChoice?> PromptForNoteAsync( ReadingAnnotation annotation );

    Task<bool> RevealSourceRangeAsync( DocumentLocation location, int length, Func<bool> current );

    Task RefreshAnnotationsAsync();

    void RedrawAnnotations();

    void UpdateAnnotationToggles();

    Control InkTools();
}
