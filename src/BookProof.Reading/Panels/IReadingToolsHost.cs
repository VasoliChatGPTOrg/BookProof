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

    ReadingSelection Peek();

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
