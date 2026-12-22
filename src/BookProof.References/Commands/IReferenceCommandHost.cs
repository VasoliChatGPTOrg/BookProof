namespace Vipl.BookProof.References;

/// <summary>What every reference command needs from the workspace that offers it (#581): the book, the owner of the dialogs and a place for the result.</summary>
public interface IReferenceCommandHost<out TOwner>
{
    TOwner Owner { get; }
    EditingSession Session { get; }

    /// <summary>Whether the workspace has closed, so a late answer must change nothing.</summary>
    bool Closed { get; }

    /// <summary>
    /// The selection of the active document as Code or Design shows it, read without cancelling anything. Null when no document text
    /// is selected, or when <paramref name="editable"/> asks for text that a command may change and this text may not.
    /// </summary>
    CitationSourceRange? Selection( bool editable );

    void UpdateContentCommands();

    void Report( string message );
}
