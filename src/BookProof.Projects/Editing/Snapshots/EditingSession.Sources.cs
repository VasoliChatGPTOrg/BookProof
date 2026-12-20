using Vipl.BookProof.Projects.Localization;

namespace Vipl.BookProof.Projects;

public sealed partial class EditingSession
{
    /// <summary>Captures content source and current Revision drafts on their owner thread before a worker reads them.</summary>
    public ImmutableDictionary<string, string> CaptureRevisionSources()
    {
        var book = Project.After ?? throw new BookOperationRefusedException( ProjectsErrors.OpenARevisionFirst );
        var sources = book.AllDocuments.ToImmutableDictionary( document => document.Path, document => document.Serialize(), StringComparer.Ordinal );
        return sources.SetItems( Buffers.Where( buffer => buffer.Side == BookSide.Revision ).Select( buffer => new KeyValuePair<string, string>( buffer.Path, buffer.Draft ) ) );
    }
}
