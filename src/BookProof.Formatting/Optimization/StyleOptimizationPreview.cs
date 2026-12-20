namespace Vipl.BookProof.Formatting;

public enum StyleOptimizationScope
{
    Selection, CurrentHtml, EntireEpub
}

public sealed record StyleOptimizationRequest( StyleOptimizationScope Scope, StyleOptimizationMode Mode,
    string? Path = null, CharacterTarget? Selection = null );

public sealed record StyleRefactorSuggestion( NamedStyleSnapshot Style, int Paragraphs, ImmutableArray<SourceFileTransformation> Files )
{
    public override string ToString() => ErrorText.Format( FormattingText.OptimizationSuggestionCount, Paragraphs );
}

public sealed class StyleOptimizationPreview
{
    public StyleOptimizationRequest Request { get; }
    public ImmutableArray<SourceFileTransformation> Files { get; }
    public ImmutableArray<StyleRefactorSuggestion> Suggestions { get; }
    public ImmutableArray<StyleOptimizationNotice> Notices { get; }
    public StyleOptimizationSummary Summary { get; }

    internal RevisionDraftStamp Stamp { get; }
    internal BookSnapshot Prepared { get; }

    internal StyleOptimizationPreview( StyleOptimizationRequest request, ImmutableArray<SourceFileTransformation> files,
        ImmutableArray<StyleRefactorSuggestion> suggestions, ImmutableArray<StyleOptimizationNotice> notices,
        StyleOptimizationSummary summary, RevisionDraftStamp stamp, BookSnapshot prepared )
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
