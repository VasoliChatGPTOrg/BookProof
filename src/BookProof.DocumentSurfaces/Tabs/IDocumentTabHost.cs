namespace Vipl.BookProof.DocumentSurfaces;

/// <summary>Services used when a tab action crosses the project, editor or command boundary.</summary>
public interface IDocumentTabHost
{
    TabControl Books { get; }
    TabControl Files { get; }
    EditingSession Session { get; }
    DocumentSurfacesSession? TabSession { get; }
    EventWork Events { get; }
    SuppressionScope Closing { get; }
    SuppressionScope Rendering { get; }
    bool Closed { get; }
    bool Writing { get; }
    bool BooksOnly { get; }

    void UpdateBookTabs();

    void UpdateBookTabStates();

    void ActivateBookSource( BookSide side, string path );

    Task RefreshAfterStructureChangeAsync();

    Task RefreshAfterDraftEditAsync();

    Task SaveLiveAsync();

    void StopLiveProofing();

    Task ExecuteAsync( string id );

    void RestoreDocumentFocus();

    void ShowStatus( string message );

    void ReportFailure( Exception failure, string message );

    void PrepareMove();

    void CancelSourceInput();

    /// <summary>Returns null if the source changed during the prompt and the answer no longer applies.</summary>
    Task<ConfirmationChoice?> ConfirmCloseAsync( SourceBuffer buffer, DocumentLocation location );
}
