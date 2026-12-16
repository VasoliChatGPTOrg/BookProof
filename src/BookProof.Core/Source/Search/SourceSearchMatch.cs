namespace Vipl.BookProof.Core;

public sealed record SourceSearchOptions( bool MatchCase = false, bool WholeWord = false, bool UseRegex = false );

public sealed record SourceSearchInput( BookSide Side, string Path, string Source, bool ReadOnly )
{
    public bool RequireXhtml { get; init; }
}

public sealed record SourceSearchMatch( SourceSearchInput Document, int Offset, int Length, int Line, int Column, string Excerpt )
{
    public DocumentSelection? Selection { get; init; }
    public IReadOnlyList<SourceTextRange>? TextRanges { get; init; }
    public bool UsesRegex { get; init; }
}

public sealed record SourceTextRange( int Offset, int Length );
