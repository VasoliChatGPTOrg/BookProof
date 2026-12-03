namespace Vipl.BookProof.Core;

public enum StyleOptimizationScope
{
    Selection, CurrentHtml, EntireEpub
}

public enum StyleOptimizationMode
{
    Conservative, Consolidate, RefactorSuggestions
}

public sealed record StyleOptimizationRequest( StyleOptimizationScope Scope, StyleOptimizationMode Mode,
    string? Path = null, CharacterTarget? Selection = null );

public sealed record StyleOptimizationSummary( int Properties = 0, int RemovedSpans = 0, int MergedSpans = 0,
    int Rules = 0, int Consolidated = 0, int Skipped = 0 )
{
    internal StyleOptimizationSummary Add( StyleOptimizationSummary other )
        => new( Properties + other.Properties, RemovedSpans + other.RemovedSpans,
            MergedSpans + other.MergedSpans, Rules + other.Rules,
            Consolidated + other.Consolidated, Skipped + other.Skipped );
}

public sealed record StyleOptimizationNotice( string Path, string Message );

public sealed record StyleRefactorSuggestion( NamedStyleSnapshot Style, int Paragraphs, ImmutableArray<SourceFileTransformation> Files )
{
    public override string ToString() => ErrorText.Format( ErrorText.OptimizationSuggestionCount, Paragraphs );
}

public sealed class StyleOptimizationPreview
{
    public StyleOptimizationRequest Request { get; }
    public ImmutableArray<SourceFileTransformation> Files { get; }
    public ImmutableArray<StyleRefactorSuggestion> Suggestions { get; }
    public ImmutableArray<StyleOptimizationNotice> Notices { get; }
    public StyleOptimizationSummary Summary { get; }

    internal StyleOptimizationStamp Stamp { get; }
    internal BookSnapshot Prepared { get; }

    internal StyleOptimizationPreview( StyleOptimizationRequest request, ImmutableArray<SourceFileTransformation> files,
        ImmutableArray<StyleRefactorSuggestion> suggestions, ImmutableArray<StyleOptimizationNotice> notices,
        StyleOptimizationSummary summary, StyleOptimizationStamp stamp, BookSnapshot prepared )
    {
        Request = request;
        Files = files;
        Suggestions = suggestions;
        Notices = notices;
        Summary = summary;
        Stamp = stamp;
        Prepared = prepared;
    }
}

internal sealed record StyleOptimizationStamp( Guid Session, long Version, BookRevision Revision,
    ImmutableArray<( SourceBuffer Buffer, int Revision )> Buffers );

internal sealed record StyleSourceRange( int Start, int End )
{
    internal bool Intersects( SourceElement element ) => element.Start < End && element.End > Start;
}

internal sealed record GeneratedSourceResult( string Text, ImmutableArray<SourceCleanupPreview> Stages,
    StyleOptimizationSummary Summary, ImmutableArray<StyleOptimizationNotice> Notices );
