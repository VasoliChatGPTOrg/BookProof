namespace Vipl.BookProof.WorkspaceModel;

/// <summary>A reader's mark on a range of one resource, whose text finds the range again after edits.</summary>
public interface ISourceMark<out TMark> where TMark : ISourceMark<TMark>
{
    BookSide Side { get; }

    string Path { get; }

    int Offset { get; }

    int Length { get; }

    string Excerpt { get; }

    /// <summary>The same mark at another place.</summary>
    TMark At( string path, int offset, int length, string excerpt );
}
