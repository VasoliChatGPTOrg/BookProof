using Vipl.BookProof.Projects.Localization;
using Vipl.BookProof.StyleEngine.Localization;

namespace Vipl.BookProof.Formatting;

internal static class StyleOptimizationPlan
{
    internal sealed record Plan( ImmutableArray<SourceFileTransformation> Files, ImmutableArray<StyleRefactorSuggestion> Suggestions,
        StyleOptimizationSummary Summary, ImmutableArray<StyleOptimizationNotice> Notices, BookSnapshot Prepared );

    internal static async Task<Plan> PreviewAsync( Book book, StyleOptimizationRequest request, ValidationProfile profile, CancellationToken ct )
    {
        if ( !book.IsEpub )
        {
            throw new BookOperationRefusedException( StyleEngineErrors.DirectFormattingRequiresRevision );
        }
        var paths = Paths( book, request );
        var range = request is { Scope: StyleOptimizationScope.Selection, Selection: { } selection }
            ? new StyleSourceRange( Math.Min( selection.Anchor, selection.Active ), Math.Max( selection.Anchor, selection.Active ) ) : null;
        if ( GeneratedStyleSheet.Existing( book, ct ) is not { } layer )
            return new( [], [], new(), [], BookSnapshot.Capture( book, ct ) );
        if ( request.Mode == StyleOptimizationMode.RefactorSuggestions )
        {
            var suggestions = StyleRefactoring.Preview( book, layer, paths, range, ct );
            return new( [], suggestions, new(), suggestions.IsEmpty ? [ new( "", FormattingText.OptimizationNoSafePatterns ) ] : [], BookSnapshot.Capture( book, ct ) );
        }
        var result = await layer.NormalizeAsync( paths, range, request.Mode, profile, ct ).ConfigureAwait( false );
        return new( result.Files, [], result.Summary, result.Notices, BookSnapshot.Capture( book, ct ) );
    }

    private static string[] Paths( Book book, StyleOptimizationRequest request )
    {
        if ( !Enum.IsDefined( request.Scope ) || !Enum.IsDefined( request.Mode ) )
        {
            throw new InvalidDataException( FormattingText.OptimizationChooseScope );
        }
        if ( request.Scope == StyleOptimizationScope.EntireEpub )
            return [ .. book.AllDocuments.Select( document => document.Path ) ];
        if ( request.Path is not { } path || book.FindDocument( path ) is null )
        {
            throw new InvalidDataException( StyleEngineErrors.SelectAnXHTMLParagraph );
        }
        if ( request.Scope == StyleOptimizationScope.Selection && ( request.Selection is not { } selection
            || selection.Path != path || selection.Source != book.GetDocumentSource( path ) || selection.Anchor == selection.Active
            || Math.Min( selection.Anchor, selection.Active ) < 0 || Math.Max( selection.Anchor, selection.Active ) > selection.Source.Length ) )
        {
            throw new BookOperationRefusedException( ProjectsErrors.OptimizationTargetChanged );
        }
        return [ path ];
    }
}
