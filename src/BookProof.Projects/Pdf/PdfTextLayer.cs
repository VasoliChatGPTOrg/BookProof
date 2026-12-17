namespace Vipl.BookProof.Projects;

/// <summary>The text layer of a scanned PDF, one entry per physical page in page order; a page without text is empty.</summary>
public sealed record PdfTextLayer( ImmutableArray<string> Pages )
{
    public bool HasText => Pages.Any( page => !string.IsNullOrWhiteSpace( page ) );
}
