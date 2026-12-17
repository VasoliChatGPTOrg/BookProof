using Vipl.BookProof.Projects.Localization;

namespace Vipl.BookProof.Notes;

/// <summary>Immutable source and resource identities for describing a note without touching live books or drafts.</summary>
public sealed class FootnoteCatalog
{
    internal ImmutableDictionary<string, string> Sources { get; }
    internal ImmutableHashSet<string> Paths { get; }

    /// <summary>Text documents in reading order: the spine first, then documents outside it.</summary>
    internal ImmutableArray<string> ReadingOrder { get; }

    /// <summary>The spine documents whose sources were captured, in spine order.</summary>
    public ImmutableArray<string> Spine { get; }

    private FootnoteCatalog( Book book, ImmutableDictionary<string, string> sources )
    {
        Sources = sources.Where( entry => book.FindDocument( entry.Key ) is not null ).ToImmutableDictionary( StringComparer.Ordinal );
        Paths = book.Resources.Keys.ToImmutableHashSet( StringComparer.Ordinal );
        var captured = Sources;
        Spine = [ .. book.Documents.Select( document => document.Path ).Where( captured.ContainsKey ) ];
        ReadingOrder = [ .. book.Documents
            .Select( document => document.Path )
            .Concat( book.AllDocuments.Select( document => document.Path ) )
            .Distinct( StringComparer.Ordinal )
            .Where( captured.ContainsKey ) ];
    }

    /// <summary>The readable content documents of a snapshot's reading order, which are both its spine and its reading order (#595).</summary>
    private FootnoteCatalog( BookSnapshot book )
    {
        Sources = book.ReadingOrder
            .Select( path => ( Path: path, Text: book.DecodedResource( path ) ) )
            .Where( document => document.Text is not null )
            .ToImmutableDictionary( document => document.Path, document => document.Text!, StringComparer.Ordinal );
        Paths = Sources.Keys.ToImmutableHashSet( StringComparer.Ordinal );
        var captured = Sources;
        Spine = [ .. book.ReadingOrder.Where( captured.ContainsKey ) ];
        ReadingOrder = Spine;
    }

    public static FootnoteCatalog Capture( EditingSession session ) => new( session.Project.After ?? throw new BookOperationRefusedException( ProjectsErrors.OpenARevisionFirst ), session.CaptureRevisionSources() );

    /// <summary>The printed documents of an immutable snapshot, read on any thread without touching the book (#595).</summary>
    public static FootnoteCatalog Capture( BookSnapshot book ) => new( book );

    public static FootnoteCatalog Capture( Book book ) => new( book, book.AllDocuments.ToImmutableDictionary( document => document.Path, document => document.Serialize(), StringComparer.Ordinal ) );
}
