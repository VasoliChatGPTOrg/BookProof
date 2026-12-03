namespace Vipl.BookProof.Core;

/// <summary>Explicit optimization prepares a private revision; callers adopt only a current, approved result.</summary>
internal static class StyleOptimizer
{
    internal sealed record Plan( ImmutableArray<SourceFileTransformation> Files, ImmutableArray<StyleRefactorSuggestion> Suggestions,
        StyleOptimizationSummary Summary, ImmutableArray<StyleOptimizationNotice> Notices, BookSnapshot Prepared );

    internal static async Task<SourceStructureResult> NormalizeLocalAsync( Book book, string path, SourceStructureResult selection,
        DirectStylesheet layer, ValidationProfile profile, CancellationToken ct, IReadOnlySet<int>? paragraphs = null )
    {
        var file = await NormalizeLocalFileAsync( book, path, selection, layer, profile, ct, paragraphs ).ConfigureAwait( false );
        return new( file.After, file.MapOffset( selection.Anchor ), file.MapOffset( selection.Active ) );
    }

    internal static async Task<SourceFileTransformation> NormalizeLocalFileAsync( Book book, string path, SourceStructureResult selection,
        DirectStylesheet layer, ValidationProfile profile, CancellationToken ct, IReadOnlySet<int>? paragraphs = null )
    {
        var inputs = GeneratedStyleNormalization.LocalInputs( selection.Text,
            path,
            book.CaptureSourceResources( ct ),
            Math.Min( selection.Anchor, selection.Active ),
            Math.Max( selection.Anchor, selection.Active ),
            false,
            ct );
        inputs = inputs with
        {
            AllowedElements = profile.AllowedElements.ToImmutableHashSet( StringComparer.Ordinal )
        };
        if ( paragraphs is not null )
        {
            inputs = inputs with
            {
                Blocks = paragraphs
            };
        }
        var result = GeneratedStyleNormalization.Preview( inputs, layer, ct );
        if ( result.Source.Text != selection.Text )
        {
            await book.ReplaceDocumentSourceAsync( path, result.Source.Text, ct ).ConfigureAwait( false );
        }
        result.Layer.RemoveUnused( book, ct );
        result.Layer.Save( book );
        return new( path, selection.Text, result.Source.Text, result.Source.Stages );
    }

    internal static async Task<Plan> PreviewAsync( Book book, StyleOptimizationRequest request, ValidationProfile profile, CancellationToken ct )
    {
        if ( !book.IsEpub )
        {
            throw new BookOperationRefusedException( ErrorText.DirectFormattingRequiresRevision );
        }
        var paths = Paths( book, request );
        var range = request.Scope == StyleOptimizationScope.Selection && request.Selection is { } selection
            ? new StyleSourceRange( Math.Min( selection.Anchor, selection.Active ), Math.Max( selection.Anchor, selection.Active ) ) : null;
        if ( DirectStylesheet.Existing( book, ct ) is not { } layer )
            return new( [], [], new(), [], BookSnapshot.Capture( book, ct ) );
        if ( request.Mode == StyleOptimizationMode.RefactorSuggestions )
        {
            var suggestions = StyleRefactoring.Preview( book, layer, paths, range, ct );
            return new( [], suggestions, new(), suggestions.IsEmpty ? [ new( "", ErrorText.OptimizationNoSafePatterns ) ] : [], BookSnapshot.Capture( book, ct ) );
        }
        var beforeResources = book.CaptureSourceResources( ct );
        var existing = EditConformance.Findings( book, profile, ct );
        var files = ImmutableArray.CreateBuilder<SourceFileTransformation>();
        var notices = ImmutableArray.CreateBuilder<StyleOptimizationNotice>();
        var summary = new StyleOptimizationSummary();
        foreach ( var path in paths )
        {
            ct.ThrowIfCancellationRequested();
            var source = book.GetDocumentSource( path );
            var inputs = new GeneratedStyleNormalization.Inputs( source, path, book.CaptureSourceResources( ct ), range, null, request.Mode,
                AllowedElements: profile.AllowedElements.ToImmutableHashSet( StringComparer.Ordinal ) );
            var result = GeneratedStyleNormalization.Preview( inputs, layer, ct );
            layer = result.Layer;
            summary = summary.Add( result.Source.Summary );
            notices.AddRange( result.Source.Notices );
            if ( result.Source.Text == source )
                continue;
            files.Add( new( path, source, result.Source.Text, result.Source.Stages ) );
            await book.ReplaceDocumentSourceAsync( path, result.Source.Text, ct ).ConfigureAwait( false );
            layer.Save( book );
        }
        var references = book.ClassReferences( ct );
        summary = summary.Add( new( Rules: layer.RemoveUnused( references ) ) );
        notices.AddRange( references.UncertainResources.Select( path => new StyleOptimizationNotice( path, ErrorText.OptimizationUncertainReferences ) ) );
        layer.Save( book );
        var beforeCss = Book.Decode( beforeResources[ layer.Path ] );
        var afterCss = Book.Decode( book.Resources[ layer.Path ] );
        if ( beforeCss != afterCss )
        {
            files.Add( new( layer.Path, beforeCss, afterCss, [ SourceOffsetMapping.Between( beforeCss, afterCss, ct ) ] ) );
        }
        EditConformance.ThrowIfIntroduced( existing, book, profile, ct );
        return new( files.ToImmutable(), [], summary, notices.ToImmutable(), BookSnapshot.Capture( book, ct ) );
    }

    private static string[] Paths( Book book, StyleOptimizationRequest request )
    {
        if ( !Enum.IsDefined( request.Scope ) || !Enum.IsDefined( request.Mode ) )
        {
            throw new InvalidDataException( ErrorText.OptimizationChooseScope );
        }
        if ( request.Scope == StyleOptimizationScope.EntireEpub )
            return [ .. book.AllDocuments.Select( document => document.Path ) ];
        if ( request.Path is not { } path || book.FindDocument( path ) is null )
        {
            throw new InvalidDataException( ErrorText.SelectAnXHTMLParagraph );
        }
        if ( request.Scope == StyleOptimizationScope.Selection && ( request.Selection is not { } selection
            || selection.Path != path || selection.Source != book.GetDocumentSource( path ) || selection.Anchor == selection.Active
            || Math.Min( selection.Anchor, selection.Active ) < 0 || Math.Max( selection.Anchor, selection.Active ) > selection.Source.Length ) )
        {
            throw new BookOperationRefusedException( ErrorText.OptimizationTargetChanged );
        }
        return [ path ];
    }
}
