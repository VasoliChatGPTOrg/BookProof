namespace Vipl.BookProof.WorkspaceModel;

/// <summary>A reader's mark on a range of one resource, whose text finds the range again after edits.</summary>
public interface ISourceMark<out TMark> where TMark : ISourceMark<TMark>
{
    BookSide Side { get; }

    string Path { get; }

    int Offset { get; }

    int Length { get; }

    string Excerpt { get; }

    /// <summary>
    /// What stands at the mark's place since a correction changed its text (#437, #438); empty once the text was deleted while the same words
    /// still stand elsewhere. Null while the text is the one that was marked.
    /// </summary>
    string? Current { get; }

    /// <summary>The same mark at another place.</summary>
    TMark At( string path, int offset, int length, string excerpt );

    /// <summary>The same mark with what stands at its place now, as <see cref="Current"/> says.</summary>
    TMark Reads( string? current );
}
