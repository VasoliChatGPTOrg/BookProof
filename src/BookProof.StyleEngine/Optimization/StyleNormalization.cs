namespace Vipl.BookProof.StyleEngine;

public enum StyleOptimizationMode
{
    Conservative, Consolidate, RefactorSuggestions
}

public sealed record StyleOptimizationSummary( int Properties = 0, int RemovedSpans = 0, int MergedSpans = 0,
    int Rules = 0, int Consolidated = 0, int Skipped = 0 )
{
    internal StyleOptimizationSummary Add( StyleOptimizationSummary other )
        => new( Properties + other.Properties, RemovedSpans + other.RemovedSpans,
            MergedSpans + other.MergedSpans, Rules + other.Rules,
            Consolidated + other.Consolidated, Skipped + other.Skipped );
}

public sealed record StyleOptimizationNotice( string Path, string Message );

public sealed record StyleSourceRange( int Start, int End )
{
    internal bool Intersects( SourceElement element ) => element.Start < End && element.End > Start;
}

internal sealed record GeneratedSourceResult( string Text, ImmutableArray<SourceCleanupPreview> Stages,
    StyleOptimizationSummary Summary, ImmutableArray<StyleOptimizationNotice> Notices );
