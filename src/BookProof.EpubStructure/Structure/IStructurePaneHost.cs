namespace Vipl.BookProof.EpubStructure;

/// <summary>A place in a text of the revision, with the text that the place was found in.</summary>
public sealed record StructurePlace( string Path, string Source, int Offset );

/// <summary>What the Structure pane needs from the workspace that hosts it.</summary>
public interface IStructurePaneHost : IPaneHost
{
    EditingSession Session { get; }

    /// <summary>The caret in the text that the editors show; null while they show the original, or no text at all.</summary>
    StructurePlace? Caret { get; }

    void Report( string message );
}

/// <summary>
/// What the Structure pane asks for the places it shows. Each change is one undoable step, and it is refused when the text of the place is no
/// longer the current one.
/// </summary>
public interface IStructureEditor
{
    Task OpenAsync( DocumentLocation location );

    /// <summary>Moves the blocks from a place to <paramref name="active"/> in the same text to the document before or after theirs.</summary>
    Task MoveBlocksAsync( StructurePlace from, int active, int direction );

    /// <summary>Splits a document into two at a boundary between its blocks.</summary>
    Task SplitAsync( StructurePlace boundary );
}
