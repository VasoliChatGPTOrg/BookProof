namespace Vipl.BookProof.Projection;

/// <summary>Start counts UTF-16 units in the identified element's text. Text is the original cited range.</summary>
public sealed record CitationAnchor( string Path, string ElementId, string Text, int Start = 0 )
{
    public bool IsValid => !string.IsNullOrWhiteSpace( Path ) && !Book.IsRemote( Path ) && Book.NormalizePath( Path ) == Path &&
        !string.IsNullOrWhiteSpace( ElementId ) && !string.IsNullOrWhiteSpace( Text ) &&
        Start >= 0 && Start <= int.MaxValue - Text.Length;
}
