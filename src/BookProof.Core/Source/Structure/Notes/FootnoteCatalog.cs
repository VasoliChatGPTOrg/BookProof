namespace Vipl.BookProof.Core;

/// <summary>Immutable source and resource identities for describing a note without touching live books or drafts.</summary>
public sealed class FootnoteCatalog
{
    internal ImmutableDictionary<string, string> Sources { get; }
    internal ImmutableHashSet<string> Paths { get; }

    /// <summary>Text documents in reading order: the spine first, then documents outside it.</summary>
    internal ImmutableArray<string> ReadingOrder { get; }

    /// <summary>The spine documents whose sources were captured, in spine order.</summary>
    internal ImmutableArray<string> Spine { get; }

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

    public static FootnoteCatalog Capture( EditingSession session ) => new( session.Project.After ?? throw new BookOperationRefusedException( ErrorText.OpenARevisionFirst ), session.CaptureRevisionSources() );

    internal static FootnoteCatalog Capture( Book book ) => new( book, book.AllDocuments.ToImmutableDictionary( document => document.Path, document => document.Serialize(), StringComparer.Ordinal ) );
}
