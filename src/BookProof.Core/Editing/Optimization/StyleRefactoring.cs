namespace Vipl.BookProof.Core;

/// <summary>Suggestions promote complete repeated paragraph patterns only after an explicit name approval.</summary>
internal static class StyleRefactoring
{
    private const int MinimumOccurrences = 2;
    private const int SuggestionLimit = 12;

    private sealed record Paragraph( string Path, SourceElement Element, NamedStyle? Basis,
        string Tag, ImmutableSortedDictionary<string, string> Properties );

    internal static ImmutableArray<StyleRefactorSuggestion> Preview( Book book, DirectStylesheet layer,
        IReadOnlyList<string> paths, StyleSourceRange? range, CancellationToken ct )
    {
        var resources = book.CaptureSourceResources( ct );
        var saved = BookStyles.SavedCatalog( book ).Where( style => !CharacterStyles.Owns( style ) )
            .ToDictionary( style => style.ClassName, StringComparer.Ordinal );
        var paragraphs = new List<Paragraph>();
        foreach ( var path in paths )
        {
            ct.ThrowIfCancellationRequested();
            var source = book.GetDocumentSource( path );
            using var model = DesignDocument.WithResources( source, path, resources );
            if ( !StyleOptimizationSafety.CanNormalize( source, model, layer, null, false, ct ) )
                continue;
            var targets = GeneratedStyleNormalization.Targets( source, range, ct );
            foreach ( var block in model.Blocks )
            {
                ct.ThrowIfCancellationRequested();
                if ( DesignDocument.SourceStart( block ) is not { } start || !targets.TryGetValue( start, out var written ) )
                    continue;
                var local = layer.PropertiesFor( block.ClassList.ToArray() );
                if ( local.Count == 0 )
                    continue;
                var bases = block.ClassList.Where( saved.ContainsKey ).Select( token => saved[ token ] ).ToArray();
                if ( bases.Length > 1 )
                    continue;
                var basis = bases.SingleOrDefault();
                var properties = basis?.Properties.ToDictionary( StringComparer.Ordinal ) ?? new( StringComparer.Ordinal );
                foreach ( var pair in local )
                {
                    properties[ pair.Key ] = pair.Value;
                }
                paragraphs.Add( new( path, written, basis, block.LocalName, properties.ToImmutableSortedDictionary( StringComparer.Ordinal ) ) );
            }
        }

        var suggestions = ImmutableArray.CreateBuilder<StyleRefactorSuggestion>();
        var patterns = paragraphs
            .GroupBy( paragraph => ( paragraph.Tag, Basis: paragraph.Basis?.Id, Identity: CssRules.PropertyIdentity( paragraph.Properties ) ) )
            .Where( group => group.Count() >= MinimumOccurrences )
            .OrderByDescending( group => group.Count() )
            .ThenBy( group => group.Key.Identity, StringComparer.Ordinal )
            .Take( SuggestionLimit );
        foreach ( var pattern in patterns )
        {
            ct.ThrowIfCancellationRequested();
            var first = pattern.First();
            var tag = HtmlGrammar.StyleBlocks.Contains( first.Tag ) ? first.Tag : null;
            var template = new NamedStyle( "suggestion", ErrorText.OptimizationSuggestedName, tag, "suggestion", first.Properties.ToDictionary( StringComparer.Ordinal ) );
            var style = BookStyles.CreateUserStyle( template, template.Name ) with
            {
                Tag = tag
            };
            var definition = BookStyles.PrepareDefinition( book, style );
            var replacementResources = resources.SetItem( definition.Path, definition.Bytes );
            var files = ImmutableArray.CreateBuilder<SourceFileTransformation>();
            var safe = true;
            foreach ( var document in pattern.GroupBy( paragraph => paragraph.Path, StringComparer.Ordinal ) )
            {
                var source = book.GetDocumentSource( document.Key );
                var edits = document.Select( paragraph => SourceClassEditing.Replace( source,
                    paragraph.Element,
                    GeneratedStyleNormalization.Tokens( paragraph.Element )
                        .Where( token => token != layer.Catalog.ScopeClass && !layer.IsOwnedClass( token ) && token != paragraph.Basis?.ClassName )
                        .Append( style.ClassName ),
                    ErrorText.OptimizationPromotePattern ) ).OfType<SourceCleanupChange>();
                var classed = SourceCleanupPreview.Apply( source, edits, ct );
                var link = SourceStylesheetLink.Preview( document.Key, classed.After, definition.Path, ct );
                using var before = DesignDocument.WithResources( source, document.Key, resources );
                using var after = DesignDocument.WithResources( link.After, document.Key, replacementResources );
                if ( !GeneratedStyleAppearance.Capture( before, null, null, ct ).Matches( GeneratedStyleAppearance.Capture( after, null, null, ct ) ) )
                {
                    safe = false;
                    break;
                }
                files.Add( new( document.Key, source, link.After, [ classed, link ] ) );
            }
            if ( safe )
            {
                suggestions.Add( new( NamedStyleSnapshot.Capture( style ), pattern.Count(), files.ToImmutable() ) );
            }
        }
        return suggestions.ToImmutable();
    }

    internal static async Task ApplyAsync( Book book, StyleRefactorSuggestion suggestion, string approvedName, CancellationToken ct )
    {
        var style = BookStyles.Validate( suggestion.Style.ToStyle() with
        {
            Name = approvedName
        } );
        var definition = BookStyles.PrepareDefinition( book, style );
        foreach ( var file in suggestion.Files )
        {
            if ( book.GetDocumentSource( file.Path ) != file.Before )
            {
                throw new BookOperationRefusedException( ErrorText.OptimizationTargetChanged );
            }
            await book.ReplaceDocumentSourceAsync( file.Path, file.After, ct ).ConfigureAwait( false );
        }
        BookStyles.SaveDefinition( book, definition );
        if ( DirectStylesheet.Existing( book, ct ) is { } layer )
        {
            layer.RemoveUnused( book, ct );
            layer.Save( book );
        }
    }
}
