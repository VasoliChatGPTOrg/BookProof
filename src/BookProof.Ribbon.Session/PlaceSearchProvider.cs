using Vipl.BookProof.BookModel;
using Vipl.BookProof.Core;
using Vipl.BookProof.Projects;
using Vipl.BookProof.SourceModel;

namespace Vipl.BookProof.Ribbon;

/// <summary>The result groups of Search Everywhere, in the order All lists them.</summary>
public enum SearchCategory
{
    All, Actions, Text, Structure, Files, Changes
}

/// <summary>
/// A Search Everywhere result that leads to a place rather than a command: a text match, a heading, ID or printed page, a
/// resource, or a comparison change. Text matches keep the books they were found in so navigation can detect later edits.
/// </summary>
public sealed record PlaceMatch( SearchCategory Category, string Title, string Detail, object Target )
{
    public IReadOnlyDictionary<BookSide, Book>? SearchedBooks { get; init; }

    /// <summary>The provider can refuse an old target immediately before the host changes selection.</summary>
    public Func<EditingSession, bool>? CanOpen { get; init; }
}

public enum FindScope
{
    CurrentDocument, Revision, Changes,

    /// <summary>Every loaded book, the revision first; Search Everywhere uses it and the Find panel does not offer it.</summary>
    LoadedBooks
}

public sealed record SearchRequest( BookSide Side, string? Path, bool Pdf, FindScope Scope, bool Rendered, SourceSearchOptions Settings, string Query );

/// <summary>One search category. A provider only receives the current search, never the palette or the window.</summary>
public delegate Task<IReadOnlyList<PlaceMatch>> FindPlaces( EditingSession session, SearchRequest request, int limit, CancellationToken ct );

public sealed record PlaceSearchProvider( SearchCategory Category, FindPlaces FindAsync );
