using Vipl.BookProof.UI.Diagnostics;
using NativeEditor = AvaloniaEdit.TextEditor;

namespace Vipl.BookProof.SourceEditing;

/// <summary>Current editor services used by source commands. The host resolves live tools and presents the dialogs.</summary>
public interface ISourceCommandHost
{
    EditingSession Session { get; }
    SourceEditingSession? SourceSession { get; }
    SourceSelectionState Selections { get; }
    EventWork Events { get; }
    ParagraphSelection? StyleSelection { get; set; }
    SourceBuffer? ActiveBuffer { get; }
    bool Closed { get; }
    ViewChoice<string>[] SourceScopes { get; }
    SourceCommandWorkflows SourceEdits { get; }
    SourceContentEdits ContentEdits { get; }
    bool ActiveSourceIsCss { get; }
    string FormatTitle { get; }
    string UndoShortcut { get; }

    /// <summary>The clock that times the pause before completion is offered while typing.</summary>
    TimeProvider TypingClock { get; }

    bool CommandRefused( string id );

    string? CommandUnavailable( string id );

    string ValidationProfileKey();

    Task ExecuteAsync( string id );

    void ActivateRenderedSubview( BookSide side, string path, EditorView renderer );

    void ShowStatus( string message );

    void CancelSynchronization();

    void UpdateDocumentStatus();

    void UpdateStyleInspector();

    NativeEditor? RevisionEditor( string path );

    bool IsCurrent( SourceBuffer buffer, NativeEditor editor );

    Task<T> ShowAsync<T>( DialogView view );

    string Text( string key );

    void CaptureWorkspaceReading();

    Task RefreshAfterDraftEditAsync();

    Task ReplaceSourceAsync( SourceBuffer buffer, string text, Func<int, int> map );

    Task<SourceCleanupPreview?> CleanupAsync( string source );

    Task<string?> SourceTagAsync( bool wrap );

    Task<LanguageSetting?> LanguageAsync( string path, SourceLanguageTarget target, bool canSet );
}
