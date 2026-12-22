namespace Vipl.BookProof.Projects;

/// <summary>A workspace that starts the commands of a feature at the content selected in it (#646).</summary>
public interface IContentEditHost
{
    /// <summary>Runs one edit of the selected content, unless the command is refused there. A newer command replaces it.</summary>
    Task RunAtSelectionAsync( string command, Func<IContentEdit, Task> edit );
}

/// <summary>
/// One command's edit of the selection it was started at, in Code or in Design (#646). The text and the offsets are those of that
/// moment. Nothing is applied after the place, the book or the latest command has changed.
/// </summary>
public interface IContentEdit
{
    EditingSession Session { get; }
    Book Book { get; }
    SourceBuffer Buffer { get; }
    string Text { get; }
    int Anchor { get; }
    int Active { get; }
    ValidationProfile Profile { get; }
    CancellationToken Cancellation { get; }

    /// <summary>The range selected in Design, or null for a caret and for a selection in Code.</summary>
    DocumentSelection? DesignRange { get; }

    bool IsCurrent { get; }

    /// <summary>Whether its document is still the active one. An applied edit keeps this, unlike <see cref="IsCurrent"/>.</summary>
    bool OwnsDocument { get; }

    /// <summary>Whether a command that only reads may still show its result: its document is active with the same text.</summary>
    bool KeepsText => !Cancellation.IsCancellationRequested && OwnsDocument && Buffer.Draft == Text;

    /// <summary>Where inserted text goes: the selected range, or for a caret in Design the place behind the character before it.</summary>
    ( int Anchor, int Active ) ReadInsertion();

    /// <summary>Applies a change to the draft as one Undo step and returns whether it was still wanted.</summary>
    Task<bool> TransformAsync( Func<string, int, int, CancellationToken, SourceStructureResult> change, string status );

    /// <summary>Selects and reports what a finished transaction wrote.</summary>
    Task ShowAsync( SourceStructureResult written, string status );

    void Report( string status );

    /// <summary>Whether the edit may still be applied. Reports <paramref name="stale"/> when it may not, unless a newer command replaced it.</summary>
    bool CanApply( string stale )
    {
        var current = IsCurrent;
        if ( !current && !Cancellation.IsCancellationRequested )
        {
            Report( stale );
        }
        return current;
    }

    /// <summary>Reads the text at the selection away from the UI thread.</summary>
    Task<T> DescribeAsync<T>( Func<string, int, int, CancellationToken, T> read ) => Task.Run( () => read( Text, Anchor, Active, Cancellation ), Cancellation );
}
